using CompanyERP.Common.Web.Security;
using CompanyERP.SharedKernel.Activity;
using CompanyERP.SharedKernel.Results;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Common.Web.Controllers;

/// <summary>What putting the parked events back did: how many were put back in the queue.</summary>
public sealed record OutboxRequeueResult(int Requeued);

/// <summary>
/// The operator's way to deliver what could not be delivered: <c>POST /internal/v1/outbox/requeue</c> puts every parked event of this service's outbox back in the queue,
/// with its attempts forgotten, and answers how many. An event is parked after the receiver has refused it repeatedly; once what was wrong at the receiving end has been put
/// right this sends them again, and none was ever dropped. It exists only on the internal loopback port and needs the internal API key (<c>scripts/ops/requeue-outbox.sh</c>
/// calls it), so it is not part of the public API and is left out of its documents.
/// <para>
/// Each service that has an outbox derives a controller from this and supplies the route (<c>internal/v{version:apiVersion}/outbox/requeue</c>), as with the system controllers.
/// </para>
/// </summary>
[ApiExplorerSettings(IgnoreApi = true)]
[InternalEndpoint]
public abstract class OutboxRequeueControllerBase(IOutboxMaintenance outbox) : ErpControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Requeue(CancellationToken cancellationToken) =>
        FromResult(Result.Success(new OutboxRequeueResult(await outbox.RequeueParkedAsync(cancellationToken))));
}
