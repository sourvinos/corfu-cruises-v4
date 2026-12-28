using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;

namespace API.Features.Sales.Ledgers {

    public interface ILedgerPdfBuilder {

        Task<string> CreatePdfLedger(LedgerCriteria criteria, int ShipOwnerId, CancellationToken cancellationToken);
        FileStreamResult OpenPdf(string filename);

    }

}