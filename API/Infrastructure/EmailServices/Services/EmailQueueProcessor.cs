using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using API.Features.CheckIn;
using API.Features.Reservations.Reservations;
using API.Features.Sales.Invoices;
using API.Features.Sales.Ledgers;
using API.Features.Sales.Receipts;
using API.Infrastructure.Account;
using API.Infrastructure.Classes;
using API.Infrastructure.Helpers;
using API.Infrastructure.Users;
using AutoMapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;

namespace API.Infrastructure.EmailServices {

    public class EmailQueueProcessor {

        #region variables

        private readonly AppDbContext context;
        private readonly EnvironmentSettings environmentSettings;
        private readonly ICheckInSendToEmail checkInSendToEmail;
        private readonly IEmailAccountSender emailAccountSender;
        private readonly IEmailInvoiceSender emailInvoiceSender;
        private readonly IEmailQueueRepository emailQueueRepo;
        private readonly IEmailReceiptSender emailReceiptSender;
        private readonly IEmailUserDetailsSender emailUserSender;
        private readonly IInvoicePdfRepository invoicePdfRepo;
        private readonly IInvoiceReadRepository invoiceReadRepo;
        private readonly ILedgerEmailSender ledgerEmailSender;
        private readonly ILedgerPdfBuilder ledgerPdfBuilder;
        private readonly IMapper mapper;
        private readonly IReceiptPdfRepository receiptPdfRepo;
        private readonly IReceiptRepository receiptRepo;
        private readonly IReservationReadRepository reservationReadRepo;
        private readonly UserManager<UserExtended> userManager;

        #endregion

        public EmailQueueProcessor(AppDbContext context, ICheckInSendToEmail checkInSendToEmail, IEmailAccountSender emailAccountSender, IEmailInvoiceSender emailInvoiceSender, IEmailQueueRepository queueRepo, IEmailReceiptSender emailReceiptSender, IEmailUserDetailsSender emailUserDetailsSender, IInvoicePdfRepository invoicePdfRepo, IInvoiceReadRepository invoiceReadRepo, ILedgerEmailSender emailSender, ILedgerPdfBuilder ledgerPdfBuilder, IMapper mapper, IOptions<EnvironmentSettings> environmentSettings, IReceiptPdfRepository receiptPdfRepo, IReceiptRepository receiptRepo, IReservationReadRepository reservationReadRepo, UserManager<UserExtended> userManager) {
            this.context = context;
            this.checkInSendToEmail = checkInSendToEmail;
            this.emailAccountSender = emailAccountSender;
            this.emailInvoiceSender = emailInvoiceSender;
            this.emailQueueRepo = queueRepo;
            this.emailReceiptSender = emailReceiptSender;
            this.emailUserSender = emailUserDetailsSender;
            this.environmentSettings = environmentSettings.Value;
            this.invoicePdfRepo = invoicePdfRepo;
            this.invoiceReadRepo = invoiceReadRepo;
            this.ledgerEmailSender = emailSender;
            this.ledgerPdfBuilder = ledgerPdfBuilder;
            this.mapper = mapper;
            this.receiptPdfRepo = receiptPdfRepo;
            this.receiptRepo = receiptRepo;
            this.reservationReadRepo = reservationReadRepo;
            this.userManager = userManager;
        }

        public async Task ProcessAsync(CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            var parameters = await context.SaleParameters.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
            if (parameters?.EmailInvoicesIsActive != true) return;
            Log.Information("Email Queue");
            var emailQueue = await emailQueueRepo.GetFirstNotCompleted(cancellationToken);
            if (emailQueue == null) return;
            if (emailQueue.Initiator == "ResetPassword") {
                await SendResetPasswordAsync(emailQueue, cancellationToken);
            }
            if (emailQueue.Initiator == "UserDetails") {
                await SendUserDetailsAsync(emailQueue, cancellationToken);
            }
            if (emailQueue.Initiator == "CheckIn" || emailQueue.Initiator == "Reservation") {
                await SendReservationAsync(emailQueue, cancellationToken);
            }
            if (emailQueue.Initiator == "Invoices") {
                await DoInvoiceTasks(emailQueue, cancellationToken);
            }
            if (emailQueue.Initiator == "Receipts") {
                await DoReceiptTasks(emailQueue, cancellationToken);
            }
            if (emailQueue.Initiator == "SaleLedgers") {
                await SendLedgerAsync(emailQueue, cancellationToken);
            }
            if (emailQueue.Initiator != "ResetPassword" && emailQueue.Initiator != "UserDetails" && emailQueue.Initiator != "CheckIn" && emailQueue.Initiator != "Reservation" && emailQueue.Initiator != "Invoices" && emailQueue.Initiator != "Receipts" && emailQueue.Initiator != "SaleLedgers") {
                emailQueue.IsSent = 3;
                emailQueueRepo.Update(emailQueue);
                Log.Warning("Email queue {EmailQueueId}: unknown initiator {Initiator}.", emailQueue.Id, emailQueue.Initiator);
            }
        }

        private async Task SendResetPasswordAsync(EmailQueue emailQueue, CancellationToken cancellationToken) {
            var x = await userManager.Users.FirstOrDefaultAsync(x => x.Id == emailQueue.EntityId.ToString(), cancellationToken);
            if (x != null) {
                var token = await userManager.GeneratePasswordResetTokenAsync(x);
                var callbackUrl = environmentSettings.BaseUrl + "/#/resetPassword?email=" + Uri.EscapeDataString(x.Email) + "&token=" + WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
                await emailAccountSender.EmailForgotPassword(x.UserName, x.Displayname, x.Email, callbackUrl, cancellationToken);
                emailQueue.IsSent = 1;
            } else {
                emailQueue.IsSent = 3;
                Log.Warning("Email queue {EmailQueueId}: user {UserId} was not found.", emailQueue.Id, emailQueue.EntityId);
            }
            emailQueueRepo.Update(emailQueue);
        }

        private async Task SendUserDetailsAsync(EmailQueue emailQueue, CancellationToken cancellationToken) {
            var x = await userManager.Users.FirstOrDefaultAsync(x => x.Id == emailQueue.EntityId.ToString(), cancellationToken);
            if (x != null) {
                await emailUserSender.EmailUserDetails(x, cancellationToken);
                emailQueue.IsSent = 1;
            } else {
                emailQueue.IsSent = 3;
                Log.Warning("Email queue {EmailQueueId}: user {UserId} was not found.", emailQueue.Id, emailQueue.EntityId);
            }
            emailQueueRepo.Update(emailQueue);
        }

        private async Task SendReservationAsync(EmailQueue emailQueue, CancellationToken cancellationToken) {
            var reservation = await reservationReadRepo.GetByIdAsync(emailQueue.EntityId.ToString(), true, cancellationToken);
            if (reservation != null) {
                await checkInSendToEmail.SendReservationToEmail(
                    mapper.Map<Reservation, CheckInBoardingPassReservationVM>(reservation),
                    cancellationToken
                );
                emailQueue.IsSent = 1;
            } else {
                emailQueue.IsSent = 3;
                Log.Warning("Email queue {EmailQueueId}: reservation {ReservationId} was not found.", emailQueue.Id, emailQueue.EntityId);
            }
            emailQueueRepo.Update(emailQueue);
        }

        private async Task DoInvoiceTasks(EmailQueue emailQueue, CancellationToken cancellationToken) {
            var invoice = await invoiceReadRepo.GetByIdForPdfAsync(emailQueue.EntityId.ToString(), cancellationToken);
            if (invoice != null) {
                if (invoicePdfRepo.BuildPdf(mapper.Map<Invoice, InvoicePdfVM>(invoice)) != "") {
                    await emailInvoiceSender.SendInvoiceToEmail(emailQueue, invoice.Customer.Email, cancellationToken);
                    await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
                    emailQueue.IsSent = 1;
                    invoice.IsEmailPending = false;
                    invoice.IsEmailSent = true;
                    await context.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                } else {
                    emailQueue.IsSent = 3;
                    emailQueueRepo.Update(emailQueue);
                    Log.Warning("Email queue {EmailQueueId}: invoice PDF generation failed for invoice {InvoiceId}.", emailQueue.Id, emailQueue.EntityId);
                }
            } else {
                emailQueue.IsSent = 3;
                emailQueueRepo.Update(emailQueue);
                Log.Warning("Email queue {EmailQueueId}: invoice {InvoiceId} was not found.", emailQueue.Id, emailQueue.EntityId);
            }
        }

        private async Task DoReceiptTasks(EmailQueue emailQueue, CancellationToken cancellationToken) {
            var receipt = await receiptRepo.GetByIdForPdfAsync(emailQueue.EntityId.ToString(), cancellationToken);
            if (receipt != null) {
                if (receiptPdfRepo.BuildPdf(mapper.Map<Receipt, ReceiptPdfVM>(receipt)) != "") {
                    await emailReceiptSender.SendReceiptToEmail(emailQueue, receipt.Customer.Email, cancellationToken);
                    await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
                    emailQueue.IsSent = 1;
                    receipt.IsEmailPending = false;
                    receipt.IsEmailSent = true;
                    await context.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                } else {
                    emailQueue.IsSent = 3;
                    emailQueueRepo.Update(emailQueue);
                    Log.Warning("Email queue {EmailQueueId}: receipt PDF generation failed for receipt {ReceiptId}.", emailQueue.Id, emailQueue.EntityId);
                }
            } else {
                emailQueue.IsSent = 3;
                emailQueueRepo.Update(emailQueue);
                Log.Warning("Email queue {EmailQueueId}: receipt {ReceiptId} was not found.", emailQueue.Id, emailQueue.EntityId);
            }
        }

        private async Task SendLedgerAsync(EmailQueue emailQueue, CancellationToken cancellationToken) {
            var ledgerCriteria = new LedgerCriteria {
                FromDate = emailQueue.FromDate,
                ToDate = emailQueue.ToDate,
                CustomerId = (int)emailQueue.CustomerId
            };
            var filenames = new List<string>();
            for (int i = 1; i <= 2; i++) {
                filenames.Add(await ledgerPdfBuilder.CreatePdfLedger(ledgerCriteria, i, cancellationToken));
            }
            var x = new EmailLedgerVM {
                CustomerId = (int)emailQueue.CustomerId,
                Filenames = filenames
            };
            await ledgerEmailSender.SendLedgerToEmail(x, cancellationToken);
            emailQueue.IsSent = 1;
            emailQueueRepo.Update(emailQueue);
        }

    }

}
