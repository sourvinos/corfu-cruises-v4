using System.Threading;
using System.Threading.Tasks;

namespace API.Features.Reservations.PickupPointsLinkTwist {

    public interface IPickupPointLinkTwist {

        Task<PickupPointLinkTwistVM[]> GetAllAsync(CancellationToken cancellationToken);
        Task<PickupPointLinkTwistVM> GetByAliasAsync(string alias, CancellationToken cancellationToken);

    }

}