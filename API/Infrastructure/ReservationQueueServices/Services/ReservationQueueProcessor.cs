using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using API.Features.Reservations.Customers;
using API.Features.Reservations.Destinations;
using API.Features.Reservations.Parameters;
using API.Features.Reservations.PickupPoints;
using API.Features.Reservations.Reservations;
using API.Infrastructure.Classes;
using API.Infrastructure.Helpers;
using AutoMapper;
using Serilog;

namespace API.Infrastructure.ReservationQueueServices {

    public class ReservationQueueProcessor {

        #region variables

        private readonly AppDbContext context;
        private readonly ICustomerRepository customerRepo;
        private readonly IDestinationRepository destinationRepo;
        private readonly IHttpClientFactory httpClientFactory;
        private readonly IMapper mapper;
        private readonly IPickupPointRepository pickupPointRepo;
        private readonly IReservationParametersRepository parametersRepo;
        private readonly IReservationQueueRepository reservationQueueRepo;
        private readonly IReservationUpdateRepository reservationUpdateRepo;
        private readonly IReservationValidation reservationValidation;

        #endregion

        public ReservationQueueProcessor(AppDbContext context, ICustomerRepository customerRepo, IDestinationRepository destinationRepo, IHttpClientFactory httpClientFactory, IMapper mapper, IPickupPointRepository pickupPointRepo, IReservationParametersRepository parametersRepo, IReservationQueueRepository reservationQueueRepo, IReservationUpdateRepository reservationUpdateRepo, IReservationValidation reservationValidation) {
            this.context = context;
            this.customerRepo = customerRepo;
            this.destinationRepo = destinationRepo;
            this.httpClientFactory = httpClientFactory;
            this.mapper = mapper;
            this.parametersRepo = parametersRepo;
            this.pickupPointRepo = pickupPointRepo;
            this.reservationQueueRepo = reservationQueueRepo;
            this.reservationUpdateRepo = reservationUpdateRepo;
            this.reservationValidation = reservationValidation;
        }

        public async Task ProcessAsync(CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            var parameters = await GetParametersAsync(cancellationToken);
            if (!parameters.LinkTwistIsActive) return;
            await UpdateQueueAsync(parameters, cancellationToken);
            await ProcessQueueAsync(parameters, cancellationToken);
        }

        private async Task UpdateQueueAsync(ReservationParametersVM parameters, CancellationToken cancellationToken) {
            var fromDate = DateHelpers.DateToISOString(DateHelpers.GetLocalDateTime().AddDays(-1));
            var toDate = DateHelpers.DateToISOString(DateHelpers.GetLocalDateTime().AddYears(1));
            using HttpClient httpClient = httpClientFactory.CreateClient();
            httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            httpClient.DefaultRequestHeaders.Add("API-Key", parameters.APIKey);
            string response;
            try {
                response = await httpClient.GetStringAsync(
                    $"{parameters.APIUrl}/bookings?activity_date_time_from={fromDate}&activity_date_time_to={toDate}",
                    cancellationToken
                );
            }
            catch (HttpRequestException ex) {
                Log.Warning(ex, "Unable to update reservation queue from LinkTwist. Existing queue items will still be processed.");
                return;
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested) {
                Log.Warning(ex, "LinkTwist request timed out. Existing queue items will still be processed.");
                return;
            }
            ReservationLinkTwist[] x;
            try {
                x = JsonSerializer.Deserialize<ReservationLinkTwist[]>(response)?
                    .OrderBy(x => x.Details?.FirstOrDefault()?.Date)
                    .ToArray();
            }
            catch (JsonException ex) {
                Log.Warning(ex, "LinkTwist returned an invalid bookings response. Existing queue items will still be processed.");
                return;
            }
            if (x == null || x.Length == 0) return;
            foreach (var item in x) {
                cancellationToken.ThrowIfCancellationRequested();
                if (item?.Details == null || item.Details.Count == 0 || item.BookingStatus != "completed") continue;
                if (await reservationQueueRepo.GetByCode(item.Code, cancellationToken) != null) continue;
                await reservationQueueRepo.CreateAsync(new ReservationQueue {
                    Code = item.Code,
                    Date = item.Details[0].Date,
                    IsImported = 0,
                    PostAt = DateHelpers.DateTimeToISOString(DateHelpers.GetLocalDateTime())
                }, cancellationToken);
                Log.Information("Reservation queue updated");
            }
        }

        private async Task ProcessQueueAsync(ReservationParametersVM parameters, CancellationToken cancellationToken) {
            using HttpClient httpClient = httpClientFactory.CreateClient();
            httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            httpClient.DefaultRequestHeaders.Add("API-Key", parameters.APIKey);
            var x = await reservationQueueRepo.GetFirstNotImported(cancellationToken);
            if (x != null) {
                using var response = await httpClient.GetAsync(
                    parameters.APIUrl + "/bookings/" + x.Code,
                    cancellationToken
               );
                if (response.StatusCode == HttpStatusCode.NotFound) {
                    await MarkAsNotImportedAsync(x, "LinkTwist booking not found: ", cancellationToken);
                    return;
                }
                response.EnsureSuccessStatusCode();
                var i = JsonSerializer.Deserialize<ReservationLinkTwist>(
                    await response.Content.ReadAsStringAsync(cancellationToken)
                );
                if (i == null) {
                    await MarkAsNotImportedAsync(x, "LinkTwist returned an empty booking response: ", cancellationToken);
                    return;
                }
                if (i.Details == null || i.Details.Count == 0) {
                    await MarkAsNotImportedAsync(x, "LinkTwist booking has no reservation details: ", cancellationToken);
                    return;
                }
                if (string.IsNullOrWhiteSpace(i.Details[0].Date)) {
                    await MarkAsNotImportedAsync(x, "LinkTwist booking has no valid date: ", cancellationToken);
                    return;
                }
                i.Date = DateHelpers.DateToISOString(DateHelpers.StringToDate(i.Details[0].Date));
                var destinations = await GetDestinationsAsync(i.Details[0].Destination);
                i.Destination = destinations.Destination;
                i.OurDestination = destinations.OurDestination;
                i.Customer = await GetCustomerAsync(i.Referer);
                i.BookingCode ??= x.Code;
                i.PickupPoint = await GetPickupPointAsync(i);
                i.Adults = i.Details.Count(x => x.Age?.Contains("adult") == true);
                i.Kids = i.Details.Count(x => x.Age?.Contains("child") == true);
                i.Free = i.Details.Count(x => x.Age?.Contains("infant") == true);
                i.TotalPax = i.Adults + i.Kids + i.Free;
                i.Notes = (i.Notes ?? "").Replace("\n", "").Replace("<br/>", "").Replace("<p>", "").Replace("</p>", "");
                var alreadyExists = await reservationQueueRepo.GetByDateAndTicketNoAsync(i.Date, i.BookingCode, cancellationToken);
                if (alreadyExists == false) {
                    i.IsValidPrimary = ValidateReservation(i);
                    if (i.IsValidPrimary) {
                        var z = new ReservationWriteDto {
                            RefNo = AttachNewRefNoToDto(i.Destination.Id),
                            PickupPointId = i.PickupPoint.Id,
                            TicketNo = i.BookingCode,
                            CustomerId = i.Customer.Id,
                            Date = i.Date,
                            DestinationId = i.OurDestination.Id,
                            DriverId = null,
                            Email = "",
                            Adults = i.Adults,
                            Kids = i.Kids,
                            Free = i.Free,
                            LinkTwistId = x.Code,
                            Phones = "",
                            PortId = AttachPortIdToDto(i.PickupPoint.Id),
                            PortAlternateId = AttachPortIdToDto(i.PickupPoint.Id),
                            Remarks = "",
                            PostAt = DateHelpers.DateTimeToISOString(DateHelpers.GetLocalDateTime()),
                            PostUser = "linktwist",
                            PutAt = DateHelpers.DateTimeToISOString(DateHelpers.GetLocalDateTime()),
                            PutUser = "linktwist",
                            Notes = i.Notes ?? "",
                        };
                        // Reservation imported
                        var q = mapper.Map<ReservationWriteDto, Reservation>(z);
                        using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
                        context.Add(q);
                        x.IsImported = 1;
                        await context.SaveChangesAsync(cancellationToken);
                        await transaction.CommitAsync(cancellationToken);
                    } else {
                        // Reservation validation failed
                        x.IsImported = 2;
                        await context.SaveChangesAsync(cancellationToken);
                        Log.Warning("Reservation queue processed with validation errors " + x.Code);
                    }
                } else {
                    // Reservation already exists
                    x.IsImported = 3;
                    await context.SaveChangesAsync(cancellationToken);
                    Log.Information("Reservation queue processed but reservation already exists");
                }
            }
        }

        private string AttachNewRefNoToDto(int destinationId) {
            return reservationUpdateRepo.AssignRefNoToNewDto(destinationId);
        }

        private int AttachPortIdToDto(int pickupPointId) {
            return reservationValidation.GetPortIdFromPickupPointId(pickupPointId);
        }

        private async Task<SimpleEntity> GetCustomerAsync(string referer) {
            if (string.IsNullOrWhiteSpace(referer)) {
                return new SimpleEntity {
                    Id = 0,
                    Description = "",
                };
            }
            var x = await customerRepo.GetByLinkTwistRefererAsync(referer);
            return new SimpleEntity {
                Id = x?.Id ?? 0,
                Description = x?.Description ?? "",
            };
        }

        private async Task<(SimpleEntity Destination, SimpleEntity OurDestination)> GetDestinationsAsync(string destination) {
            var empty = new SimpleEntity {
                Id = 0,
                Description = ""
            };
            if (string.IsNullOrWhiteSpace(destination)) {
                return (empty, empty);
            }
            var x = await destinationRepo.GetByLinkTwistAsync(destination);
            if (x == null) {
                return (empty, empty);
            }
            var z = await destinationRepo.GetByLinkedIdAsync(x.LinkedId);
            return (
                new SimpleEntity {
                    Id = x.Id,
                    Description = x.Description
                },
                new SimpleEntity {
                    Id = z?.Id ?? 0,
                    Description = z?.Description ?? ""
                }
            );
        }

        private async Task<ReservationParametersVM> GetParametersAsync(CancellationToken cancellationToken) {
            var parameters = await parametersRepo.GetAsync(cancellationToken);
            return new ReservationParametersVM {
                APIKey = parameters.LinkTwistIsDemo ? parameters.LinkTwistDemoAPIKey : parameters.LinkTwistLiveAPIKey,
                APIUrl = parameters.LinkTwistIsDemo ? parameters.LinkTwistDemoUrl : parameters.LinkTwistLiveUrl,
                LinkTwistIsActive = parameters.LinkTwistIsActive
            };
        }

        private async Task<SimpleEntity> GetPickupPointAsync(ReservationLinkTwist reservation) {
            var x = reservation.Extras?.Count > 0 ||
                reservation.Destination.Description?.Contains("- no transfer", StringComparison.CurrentCultureIgnoreCase) == true
                ? await pickupPointRepo.GetByDescriptionAsync(reservation.Details[0].Port)
                : await pickupPointRepo.GetTempAsync("- transfer");
            return new SimpleEntity {
                Id = x?.Id ?? 0,
                Description = x?.Description ?? ""
            };
        }

        private static bool ValidateReservation(ReservationLinkTwist reservation) {
            return !string.IsNullOrWhiteSpace(reservation.Destination.Description) &&
                !string.IsNullOrWhiteSpace(reservation.OurDestination.Description) &&
                !string.IsNullOrWhiteSpace(reservation.Customer.Description) &&
                !string.IsNullOrWhiteSpace(reservation.PickupPoint.Description) &&
                reservation.TotalPax > 0;
        }

        private async Task MarkAsNotImportedAsync(ReservationQueue queue, string message, CancellationToken cancellationToken) {
            queue.IsImported = 2;
            await context.SaveChangesAsync(cancellationToken);
            Log.Warning(message + queue.Code);
        }

    }

}