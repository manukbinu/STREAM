using Asp.Versioning;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.SharedKernel.Activity;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Administration.API.Controllers;

/// <summary>Puts Administration's parked events (activity, and the companies and branches it sends to Identity) back in the queue (<c>POST /internal/v1/outbox/requeue</c>); see <see cref="OutboxRequeueControllerBase"/>.</summary>
[ApiVersion("1.0")]
[Route("internal/v{version:apiVersion}/outbox/requeue")]
public sealed class OutboxController(IOutboxMaintenance outbox) : OutboxRequeueControllerBase(outbox);
