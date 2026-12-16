using System.Threading;
using System.Threading.Tasks;

namespace API.Features.Reservations.Reservations {

    public interface IReservationSendToEmail {

        Task SendReservationToEmail(BoardingPassReservationVM reservation, CancellationToken cancellationToken);

    }

}