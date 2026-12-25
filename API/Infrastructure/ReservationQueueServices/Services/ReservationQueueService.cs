using System;
using System.Threading;
using System.Threading.Tasks;
using API.Infrastructure.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;

namespace API.Infrastructure.ReservationQueueServices {

    public class ReservationQueueService : BackgroundService {

        #region variables

        private readonly IServiceScopeFactory scopeFactory;
        private readonly EnvironmentSettings environmentSettings;

        #endregion

        public ReservationQueueService(IServiceScopeFactory scopeFactory, IOptions<EnvironmentSettings> environmentSettings) {
            this.scopeFactory = scopeFactory;
            this.environmentSettings = environmentSettings.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
            while (!stoppingToken.IsCancellationRequested) {
                try {
                    await Task.Delay(
                        TimeSpan.FromSeconds(environmentSettings.ReservationsSecondsDelay),
                        stoppingToken
                    );
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var processor = scope.ServiceProvider.GetRequiredService<ReservationQueueProcessor>();
                    await processor.ProcessAsync(stoppingToken);
                    Log.Information("Reservation queue service cycle completed.");
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) {
                    break;
                }
                catch (Exception ex) {
                    Log.Error(ex, "Reservation queue processing failed");
                }
            }
        }

    }

}