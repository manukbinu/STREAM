using Asp.Versioning;
using CompanyERP.Common.Web.Controllers;
using CompanyERP.SharedKernel.Activity;
using Microsoft.AspNetCore.Mvc;

namespace CompanyERP.Identity.API.Controllers;

/// <summary>Puts Identity's parked activity events back in the queue (<c>POST /internal/v1/outbox/requeue</c>); see <see cref="OutboxRequeueControllerBase"/>.</summary>
[ApiVersion("1.0")]
[Route("internal/v{version:apiVersion}/outbox/requeue")]
public sealed class OutboxController(IOutboxMaintenance outbox) : OutboxRequeueControllerBase(outbox);
