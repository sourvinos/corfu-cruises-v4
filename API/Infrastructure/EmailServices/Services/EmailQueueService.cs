using System;
using System.Threading;
using System.Threading.Tasks;
using API.Infrastructure.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;

namespace API.Infrastructure.EmailServices {

    public class EmailQueueService : BackgroundService {

        #region variables

        private readonly EnvironmentSettings environmentSettings;
        private readonly IServiceScopeFactory scopeFactory;

        #endregion

        public EmailQueueService(IOptions<EnvironmentSettings> environmentSettings, IServiceScopeFactory scopeFactory) {
            this.environmentSettings = environmentSettings.Value;
            this.scopeFactory = scopeFactory;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
            while (!stoppingToken.IsCancellationRequested) {
                try {
                    await Task.Delay(
                        TimeSpan.FromSeconds(environmentSettings.EmailSecondsDelay),
                        stoppingToken
                    );
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var processor = scope.ServiceProvider.GetRequiredService<EmailQueueProcessor>();
                    await processor.ProcessAsync(stoppingToken);
                    Log.Information("Email queue service cycle completed.");
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) {
                    break;
                }
                catch (Exception ex) {
                    Log.Error(ex, "Email queue processing failed");
                }
            }
        }

    }

}
