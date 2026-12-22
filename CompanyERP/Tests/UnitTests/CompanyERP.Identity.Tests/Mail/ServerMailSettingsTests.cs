using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.Identity.Infrastructure.Email;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CompanyERP.Identity.Tests.Mail;

/// <summary>How the organization's own mail goes where nobody has set it up on the screen: what the server's configuration file says, and on a developer's machine a folder.</summary>
public sealed class ServerMailSettingsTests
{
    private sealed class Machine(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "CompanyERP.Identity.Tests";

        public string ContentRootPath { get; set; } = "/srv/identity";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static MailRoute? RouteOf(EmailOptions options, string environment = "Development") =>
        new ServerMailSettings(Options.Create(options), new Machine(environment)).Organization;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void On_a_developers_machine_mail_is_written_into_a_folder_even_when_the_file_leaves_the_sender_empty(string? sender)
    {
        // The committed settings have the sender as an empty text, which is not an address.
        var route = RouteOf(new EmailOptions { FromAddress = sender, PickupDirectory = "mail" }).ShouldNotBeNull();

        (route.Method, route.Host).ShouldBe((MailRoute.PickupMethod, "/srv/identity/mail"));
        route.SenderAddress.ShouldEndWith(".example");
    }

    [Fact]
    public void The_sender_the_file_names_is_the_sender() =>
        RouteOf(new EmailOptions { FromAddress = " buying@company.example ", PickupDirectory = "mail" }).ShouldNotBeNull().SenderAddress.ShouldBe("buying@company.example");

    [Fact]
    public void A_mail_server_goes_before_the_folder_and_is_from_its_account_when_the_file_names_no_sender()
    {
        var route = RouteOf(new EmailOptions { Host = "smtp.company.example", FromAddress = string.Empty, Username = "mailer@company.example", PickupDirectory = "mail" }).ShouldNotBeNull();

        (route.Method, route.Host, route.SenderAddress).ShouldBe((MailMethods.Smtp, "smtp.company.example", "mailer@company.example"));
    }

    [Fact]
    public void A_production_server_writes_mail_into_no_folder() =>
        RouteOf(new EmailOptions { PickupDirectory = "mail" }, "Production").ShouldBeNull();
}
