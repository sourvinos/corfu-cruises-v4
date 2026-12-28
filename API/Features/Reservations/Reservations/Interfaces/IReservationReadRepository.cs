using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using API.Infrastructure.Interfaces;

namespace API.Features.Reservations.Reservations {

    public interface IReservationReadRepository : IRepository<Reservation> {

        IQueryable<ReservationListVM> GetByDateAsync(string date);
        IQueryable<ReservationListVM> GetByRefNoAsync(string refNo);
        Task<string> GetByCodeAsync(string ticketNo);
        Task<ReservationDriverGroupVM> GetByDateAndDriverAsync(string date, int driverId);
        Task<Reservation> GetByIdAsync(string reservationId, bool includeTables, CancellationToken cancellationToken);
        Task<Reservation> GetByIdForPatchEmailSent(string reservationId);

    }

}