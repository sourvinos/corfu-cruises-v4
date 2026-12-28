using System.Threading;
using System.Threading.Tasks;
using API.Infrastructure.Interfaces;

namespace API.Infrastructure.EmailServices {

    public interface IEmailQueueRepository : IRepository<EmailQueue> {

        Task<EmailQueue> GetFirstNotCompleted(CancellationToken cancellationToken);
        Task<EmailQueue> GetByIdAsync(string entityId);
        EmailQueue CreateEmailQueue(EmailQueueDto emailQueue);

    }

}