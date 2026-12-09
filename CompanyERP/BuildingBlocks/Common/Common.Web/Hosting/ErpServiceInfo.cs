namespace CompanyERP.Common.Web.Hosting;

/// <summary>Identity of the running service. <see cref="Name"/> is a lowercase value from <c>ServiceNames</c>.</summary>
public sealed record ErpServiceInfo(string Name, string DisplayName);
