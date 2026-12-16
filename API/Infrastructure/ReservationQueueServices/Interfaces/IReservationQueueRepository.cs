using System.Threading;
using System.Threading.Tasks;
using API.Infrastructure.Interfaces;

namespace API.Infrastructure.ReservationQueueServices {

    public interface IReservationQueueRepository : IRepository<ReservationQueue> {

        Task<ReservationQueue> GetFirstNotImported(CancellationToken cancellationToken);
        Task<ReservationQueue> GetByCode(string code, CancellationToken cancellationToken);
        Task<bool> GetByDateAndTicketNoAsync(string date, string ticketNo, CancellationToken cancellationToken);
        void UpdateQueue(ReservationQueue queue);
        Task<ReservationQueue> CreateAsync(ReservationQueue entity, CancellationToken cancellationToken);

    }

}