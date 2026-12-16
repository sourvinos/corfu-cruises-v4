using System.Threading.Tasks;
using API.Infrastructure.Users;
using API.Infrastructure.Classes;
using API.Infrastructure.Implementations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Linq;
using API.Infrastructure.Helpers;
using System.Threading;

namespace API.Infrastructure.ReservationQueueServices {

    public class ReservationQueueRepository : Repository<ReservationQueue>, IReservationQueueRepository {

        public ReservationQueueRepository(AppDbContext appDbContext, IHttpContextAccessor httpContext, IOptions<TestingEnvironment> settings, UserManager<UserExtended> userManager) : base(appDbContext, httpContext, settings, userManager) { }

        public async Task<ReservationQueue> GetFirstNotImported(CancellationToken cancellationToken) {
            return await context.ReservationQueues
                .OrderBy(x => x.Date)
                .FirstOrDefaultAsync(x => x.IsImported == 0, cancellationToken);
        }

        public async Task<ReservationQueue> GetByCode(string code, CancellationToken cancellationToken) {
            return await context.ReservationQueues
                .FirstOrDefaultAsync(x => x.Code == code, cancellationToken);
        }

        public async Task<bool> GetByDateAndTicketNoAsync(string date, string ticketNo, CancellationToken cancellationToken) {
            var x = await context.Reservations.FirstOrDefaultAsync(x => x.Date == DateHelpers.StringToDate(date) && x.TicketNo == ticketNo, cancellationToken);
            return x != null;
        }

        public void UpdateQueue(ReservationQueue queue) {
            context.ReservationQueues.Update(queue);
        }

        public async Task<ReservationQueue> CreateAsync(ReservationQueue entity, CancellationToken cancellationToken) {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            context.Add(entity);
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return entity;
        }

    }

}