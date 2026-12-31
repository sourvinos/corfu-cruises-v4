using System;
using System.Collections.Generic;
using System.Linq;
using API.Infrastructure.Users;
using API.Infrastructure.Classes;
using API.Infrastructure.Extensions;
using API.Infrastructure.Helpers;
using API.Infrastructure.Implementations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using API.Features.Reservations.Destinations;

namespace API.Features.Reservations.Reservations {

    public class ReservationCalendar : Repository<Reservation>, IReservationCalendar {

        private readonly UserManager<UserExtended> userManager;
        private readonly IHttpContextAccessor httpContext;

        public ReservationCalendar(AppDbContext context, IHttpContextAccessor httpContext, IOptions<TestingEnvironment> testingEnvironment, UserManager<UserExtended> userManager) : base(context, httpContext, testingEnvironment, userManager) {
            this.httpContext = httpContext;
            this.userManager = userManager;
        }

        public IEnumerable<ReservationCalendarGroupVM> GetForCalendar(string fromDate, string toDate) {
            return CreateCalendar(GetSchedules(fromDate, toDate), GetReservations(fromDate, toDate), context.Destinations.ToList());
        }

        /// <summary>
        ///     Gets all schedules for the selected period
        /// </summary>
        /// <param name="fromDate"></param>
        /// <param name="toDate"></param>
        /// <returns>
        ///     A list of ScheduleVM objects
        /// </returns>
        private IList<ScheduleVM> GetSchedules(string fromDate, string toDate) {
            var x = context.Schedules
                .Include(x => x.Destination)
                .Where(x => x.Date >= DateTime.Parse(fromDate) && x.Date <= DateTime.Parse(toDate))
                .GroupBy(x => new { x.Date, x.DestinationId, x.Destination.Abbreviation, x.Destination.Description })
                .OrderBy(x => x.Key.Date).ThenBy(x => x.Key.DestinationId)
                .Select(x => new ScheduleVM {
                    Date = DateHelpers.DateToISOString(x.Key.Date),
                    Destination = new DestinationVM {
                        Id = x.Key.DestinationId,
                        Abbreviation = x.Key.Abbreviation,
                        Description = x.Key.Description
                    }
                }).ToList();
            return x;
        }

        /// <summary>
        ///     Gets all reservations for the selected period
        /// </summary>
        /// <param name="fromDate"></param>
        /// <param name="toDate"></param>
        /// <returns>
        ///     A list of ReservationVM objects
        /// </returns>
        private IList<ReservationVM> GetReservations(string fromDate, string toDate) {
            return Identity.IsUserAdmin(httpContext)
                ? GetReservationsFromAllUsers(fromDate, toDate)
                : GetReservationsFromConnectedSimpleUser(fromDate, toDate);
        }

        /// <summary>
        ///     1. Calculates the pax property of the schedules list from the reservations totalPax based on the date and the destination
        ///     2. Groups the schedules list by date and destination
        /// </summary>
        /// <param name="schedules"></param>
        /// <param name="reservations"></param>
        /// <returns>
        ///     A list of ReservationCalendarGroupVM objects
        /// </returns>
        private static IEnumerable<ReservationCalendarGroupVM> CreateCalendar(IList<ScheduleVM> schedules, IList<ReservationVM> reservations, IList<Destination> allDestinations) {
            foreach (var schedule in schedules) {
                schedule.Pax = reservations
                    .Where(x => x.Date == schedule.Date && x.DestinationId == schedule.Destination.Id)
                    .Select(x => x.Pax)
                    .SingleOrDefault();
            }
            var calendar = schedules.GroupBy(x => x.Date).Select(x => new ReservationCalendarGroupVM {
                Date = x.Key,
                Destinations = x.GroupBy(v => new { v.Destination.Id, v.Destination.Abbreviation, v.Destination.Description, v.Pax }).Select(x => new DestinationCalendarVM {
                    Id = x.Key.Id,
                    Abbreviation = x.Key.Abbreviation,
                    Description = x.Key.Description,
                    Pax = x.Key.Pax,
                    HasSchedule = true
                }),
                Pax = x.Sum(x => x.Pax)
            }).ToList();
            var reservationGroups = reservations
                .GroupBy(x => new { x.Date, x.DestinationId })
                .Where(x => !schedules.Any(s => s.Date == x.Key.Date && s.Destination.Id == x.Key.DestinationId));
            foreach (var reservationGroup in reservationGroups) {
                var destination = allDestinations.Single(x => x.Id == reservationGroup.Key.DestinationId);
                var pax = reservationGroup.Sum(x => x.Pax);
                var group = calendar.FirstOrDefault(x => x.Date == reservationGroup.Key.Date);
                var destinationVM = new DestinationCalendarVM {
                    Id = destination.Id,
                    Abbreviation = destination.Abbreviation,
                    Description = destination.Description,
                    Pax = pax,
                    HasSchedule = false
                };
                if (group == null) {
                    calendar.Add(new ReservationCalendarGroupVM {
                        Date = reservationGroup.Key.Date,
                        Destinations = [destinationVM],
                        Pax = pax
                    });
                } else {
                    group.Destinations = group.Destinations.Append(destinationVM).ToList();
                    group.Pax += pax;
                }
            }
            return calendar.OrderBy(x => x.Date);
        }

        /// <summary>
        ///     Gets the reservations of all users for a selected period
        /// </summary>
        /// <param name="schedules"></param>
        /// <param name="reservations"></param>
        /// <returns>
        ///     A list of ReservationVM objects
        /// </returns>
        private IList<ReservationVM> GetReservationsFromAllUsers(string fromDate, string toDate) {
            return context.Reservations
                .Where(x => x.Date >= DateTime.Parse(fromDate) && x.Date <= DateTime.Parse(toDate))
                .GroupBy(x => new { x.Date, x.DestinationId, x.Destination.Description, x.Destination.Abbreviation })
                .OrderBy(x => x.Key.Date).ThenBy(x => x.Key.DestinationId)
                .Select(x => new ReservationVM {
                    Date = DateHelpers.DateToISOString(x.Key.Date),
                    DestinationId = x.Key.DestinationId,
                    Pax = x.Sum(x => x.TotalPax)
                }).ToList();
        }

        /// <summary>
        ///     Gets the reservations of the connected simple user for a selected period
        /// </summary>
        /// <param name="schedules"></param>
        /// <param name="reservations"></param>
        /// <returns>
        ///     A list of ReservationVM objects
        /// </returns>
        private IList<ReservationVM> GetReservationsFromConnectedSimpleUser(string fromDate, string toDate) {
            var simpleUser = Identity.GetConnectedUserId(httpContext);
            var connectedUserDetails = Identity.GetConnectedUserDetails(userManager, simpleUser);
            return context.Reservations
                .Where(x => x.Date >= DateTime.Parse(fromDate) && x.Date <= DateTime.Parse(toDate) && x.CustomerId == connectedUserDetails.CustomerId)
                .GroupBy(x => new { x.Date, x.DestinationId, x.Destination.Description, x.Destination.Abbreviation })
                .OrderBy(x => x.Key.Date).ThenBy(x => x.Key.DestinationId)
                .Select(x => new ReservationVM {
                    Date = DateHelpers.DateToISOString(x.Key.Date),
                    DestinationId = x.Key.DestinationId,
                    Pax = x.Sum(x => x.TotalPax)
                }).ToList();
        }

    }

}