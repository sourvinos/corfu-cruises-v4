using System.Threading.Tasks;
using API.Features.Reservations.Parameters;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using API.Features.Reservations.Reservations;
using System.Threading;

namespace API.Features.Reservations.PickupPointsLinkTwist {

    public class PickupPointLinkTwist : IPickupPointLinkTwist {

        #region variables

        private readonly IHttpClientFactory httpClientFactory;
        private readonly IReservationParametersRepository parametersRepo;

        #endregion

        public PickupPointLinkTwist(IHttpClientFactory httpClientFactory, IReservationParametersRepository parametersRepo) {
            this.httpClientFactory = httpClientFactory;
            this.parametersRepo = parametersRepo;
        }

        public async Task<PickupPointLinkTwistVM[]> GetAllAsync(CancellationToken cancellationToken) {
            var parameters = await GetParametersAsync(cancellationToken);
            using HttpClient httpClient = httpClientFactory.CreateClient();
            httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            httpClient.DefaultRequestHeaders.Add("API-Key", parameters.APIKey);
            return JsonSerializer.Deserialize<PickupPointLinkTwistVM[]>(await httpClient.GetStringAsync($"{parameters.APIUrl}/extras")) ?? throw new JsonException("LinkTwist returned an empty extras response.");
        }

        public async Task<PickupPointLinkTwistVM> GetByAliasAsync(string alias, CancellationToken cancellationToken) {
            var parameters = await GetParametersAsync(cancellationToken);
            using HttpClient httpClient = httpClientFactory.CreateClient();
            httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            httpClient.DefaultRequestHeaders.Add("API-Key", parameters.APIKey);
            return JsonSerializer.Deserialize<PickupPointLinkTwistVM>(await httpClient.GetStringAsync($"{parameters.APIUrl}/extras/{alias}")) ?? throw new JsonException("LinkTwist returned an empty extra response.");
        }

        private async Task<ReservationParametersVM> GetParametersAsync(CancellationToken cancellationToken) {
            var parameters = await parametersRepo.GetAsync(cancellationToken);
            return new ReservationParametersVM {
                APIKey = parameters.LinkTwistIsDemo ? parameters.LinkTwistDemoAPIKey : parameters.LinkTwistLiveAPIKey,
                APIUrl = parameters.LinkTwistIsDemo ? parameters.LinkTwistDemoUrl : parameters.LinkTwistLiveUrl
            };
        }

    }

}