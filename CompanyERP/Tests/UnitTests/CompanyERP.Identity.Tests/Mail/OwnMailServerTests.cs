using System.Net;
using System.Net.Sockets;
using CompanyERP.Identity.Application.Abstractions;
using CompanyERP.Identity.Application.Mail;
using CompanyERP.Identity.Domain.Mail;
using CompanyERP.Identity.Infrastructure.Email;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CompanyERP.Identity.Tests.Mail;

/// <summary>A mail server a person names for themselves (docs/adr/0054): what is allowed to be named, what is looked at before it is connected to, and when a saved password may go on being used.</summary>
public sealed class OwnMailServerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Policy(bool allowLocal = false, params int[] ports) : IOwnMailServerPolicy
    {
        public IReadOnlyList<int> Ports { get; } = ports.Length == 0 ? OwnMailServerRules.DefaultPorts : ports;

        public bool AllowLocal { get; } = allowLocal;
    }

    private sealed class Machine(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "CompanyERP.Identity.Tests";

        public string ContentRootPath { get; set; } = "/";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static readonly Policy Strict = new();
    private static readonly Policy Local = new(allowLocal: true);

    // --- which addresses are the public internet's ---

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("1.1.1.1")]
    [InlineData("142.250.74.109")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.1")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.1")]
    [InlineData("2a00:1450:4001:81c::200a")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("2002:0808:0808::1")]
    public void An_address_of_the_public_internet_is_public(string text) => PublicAddress.IsPublic(IPAddress.Parse(text)).ShouldBeTrue(text);

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("0.1.2.3")]
    [InlineData("10.0.0.1")]
    [InlineData("10.255.255.255")]
    [InlineData("100.64.0.1")]
    [InlineData("100.127.255.255")]
    [InlineData("127.0.0.1")]
    [InlineData("127.255.255.254")]
    [InlineData("169.254.169.254")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.0.0.1")]
    [InlineData("192.0.2.7")]
    [InlineData("192.88.99.1")]
    [InlineData("192.168.0.1")]
    [InlineData("198.18.0.1")]
    [InlineData("198.19.255.255")]
    [InlineData("198.51.100.9")]
    [InlineData("203.0.113.9")]
    [InlineData("224.0.0.1")]
    [InlineData("239.255.255.255")]
    [InlineData("240.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456:789a::1")]
    [InlineData("fec0::1")]
    [InlineData("ff02::1")]
    [InlineData("::ffff:10.0.0.5")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("64:ff9b::7f00:1")]
    [InlineData("2001:db8::1")]
    [InlineData("2001::1")]
    [InlineData("2001:1::1")]
    [InlineData("2002:7f00:0001::1")]
    [InlineData("2002:0a00:0001::1")]
    [InlineData("3fff::1")]
    public void An_address_that_is_not_the_public_internets_is_not_public(string text) => PublicAddress.IsPublic(IPAddress.Parse(text)).ShouldBeFalse(text);

    // --- what may be named ---

    [Theory]
    [InlineData("smtp.gmail.com")]
    [InlineData("SMTP.Office365.com")]
    [InlineData("smtp.mail.yahoo.com.")]
    [InlineData("mail.example.test")]
    [InlineData("  smtp.gmail.com  ")]
    [InlineData("8.8.8.8")]
    [InlineData("2606:4700:4700::1111")]
    public void A_name_on_the_public_internet_may_be_named(string host) => OwnMailServerRules.HostProblem(host, Strict).ShouldBeNull();

    [Theory]
    [InlineData(null, "Enter the mail server.")]
    [InlineData("", "Enter the mail server.")]
    [InlineData("   ", "Enter the mail server.")]
    [InlineData("smtp.example.test:25", "Enter a server name")]
    [InlineData("user@smtp.example.test", "Enter a server name")]
    [InlineData("smtp.example.test/path", "Enter a server name")]
    [InlineData("smtp example.test", "Enter a server name")]
    [InlineData("-smtp.example.test", "Enter a server name")]
    public void What_is_not_a_name_is_not_taken_for_one(string? host, string said) => OwnMailServerRules.HostProblem(host, Strict).ShouldNotBeNull().ShouldStartWith(said);

    [Theory]
    [InlineData("localhost")]
    [InlineData("LOCALHOST.")]
    [InlineData("mailserver")]
    [InlineData("exchange")]
    [InlineData("mail.local")]
    [InlineData("mail.office.internal")]
    [InlineData("nas.lan")]
    [InlineData("mail.intranet")]
    [InlineData("mail.corp")]
    [InlineData("mail.home.arpa")]
    [InlineData("127.0.0.1")]
    [InlineData("127.1")]
    [InlineData("2130706433")]
    [InlineData("10.1.2.3")]
    [InlineData("192.168.0.9")]
    [InlineData("169.254.169.254")]
    [InlineData("[::1]")]
    [InlineData("::1")]
    [InlineData("::ffff:10.0.0.5")]
    [InlineData("fd00::1")]
    public void A_machine_on_this_machine_or_in_a_private_network_may_not_be_named(string host) =>
        OwnMailServerRules.HostProblem(host, Strict).ShouldBe(OwnMailServerRules.HostNotPublic, host);

    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.5")]
    [InlineData("mailserver")]
    [InlineData("mail.local")]
    public void On_a_developers_machine_such_a_server_may_be_named_for_testing(string host) => OwnMailServerRules.HostProblem(host, Local).ShouldBeNull(host);

    [Theory]
    [InlineData(25)]
    [InlineData(587)]
    [InlineData(2525)]
    public void The_ports_mail_is_submitted_on_may_be_named(int port) => OwnMailServerRules.PortProblem(port, Strict).ShouldBeNull();

    [Theory]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(80)]
    [InlineData(443)]
    [InlineData(465)]
    [InlineData(3306)]
    [InlineData(5432)]
    [InlineData(6379)]
    [InlineData(8080)]
    public void Another_port_may_not_be_named_so_that_the_server_cannot_be_made_to_knock_on_other_doors(int port) =>
        OwnMailServerRules.PortProblem(port, Strict).ShouldNotBeNull().ShouldContain("587");

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public void A_port_is_a_number_from_one_to_65535(int port) => OwnMailServerRules.PortProblem(port, Local).ShouldBe("The port is a number from 1 to 65535.");

    [Fact]
    public void A_developers_machine_may_name_any_port_and_the_ports_may_be_changed_in_the_configuration()
    {
        OwnMailServerRules.PortProblem(1025, Local).ShouldBeNull();
        OwnMailServerRules.PortProblem(1025, new Policy(allowLocal: false, 1025)).ShouldBeNull();
        OwnMailServerRules.PortProblem(587, new Policy(allowLocal: false, 1025)).ShouldNotBeNull();
    }

    [Fact]
    public void The_connection_has_to_be_secure_except_on_a_developers_machine()
    {
        OwnMailServerRules.SecurityProblem(true, Strict).ShouldBeNull();
        OwnMailServerRules.SecurityProblem(false, Strict).ShouldNotBeNull();
        OwnMailServerRules.SecurityProblem(false, Local).ShouldBeNull();
    }

    // --- what is looked at before the server is connected to ---

    private static OwnMailServerGuard Guard(IOwnMailServerPolicy policy, Func<string, IPAddress[]> answers, List<string>? asked = null) =>
        new(policy, (name, _) =>
        {
            asked?.Add(name);
            return Task.FromResult(answers(name));
        });

    [Fact]
    public async Task A_name_whose_addresses_are_all_public_is_connected_to()
    {
        var asked = new List<string>();
        var guard = Guard(Strict, _ => [IPAddress.Parse("142.250.74.109"), IPAddress.Parse("2a00:1450:4001:81c::200a")], asked);

        await guard.EnsureAsync("smtp.gmail.com", 587, Ct);

        asked.ShouldBe(["smtp.gmail.com"]);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.0.0.5")]
    [InlineData("169.254.169.254")]
    [InlineData("::1")]
    [InlineData("fd00::7")]
    public async Task A_name_that_points_into_the_network_the_server_runs_in_is_not_connected_to(string answer)
    {
        var guard = Guard(Strict, _ => [IPAddress.Parse(answer)]);

        var refused = await Should.ThrowAsync<MailDeliveryException>(() => guard.EnsureAsync("mail.evil-example.test", 587, Ct));

        refused.Message.ShouldContain("not on the public internet");
    }

    [Fact]
    public async Task One_address_inside_among_public_ones_is_enough_to_refuse_it()
    {
        // A name can have several addresses and the connection may take any of them.
        var guard = Guard(Strict, _ => [IPAddress.Parse("8.8.8.8"), IPAddress.Parse("10.0.0.5")]);

        await Should.ThrowAsync<MailDeliveryException>(() => guard.EnsureAsync("mail.evil-example.test", 587, Ct));
    }

    [Fact]
    public async Task A_name_that_cannot_be_found_or_has_no_address_is_said_to_be_so()
    {
        var unknown = new OwnMailServerGuard(Strict, (_, _) => throw new SocketException((int)SocketError.HostNotFound));
        (await Should.ThrowAsync<MailDeliveryException>(() => unknown.EnsureAsync("nowhere.example.test", 587, Ct))).Message.ShouldContain("could not be found");

        var none = Guard(Strict, _ => []);
        (await Should.ThrowAsync<MailDeliveryException>(() => none.EnsureAsync("nowhere.example.test", 587, Ct))).Message.ShouldContain("could not be found");
    }

    [Fact]
    public async Task What_the_rules_refused_when_it_was_saved_is_refused_again_before_connecting_and_nothing_is_looked_up()
    {
        var asked = new List<string>();
        var guard = Guard(Strict, _ => [IPAddress.Parse("8.8.8.8")], asked);

        await Should.ThrowAsync<MailDeliveryException>(() => guard.EnsureAsync("localhost", 587, Ct));
        await Should.ThrowAsync<MailDeliveryException>(() => guard.EnsureAsync("10.0.0.5", 587, Ct));
        await Should.ThrowAsync<MailDeliveryException>(() => guard.EnsureAsync("smtp.gmail.com", 5432, Ct));
        await Should.ThrowAsync<MailDeliveryException>(() => guard.EnsureAsync(null, 587, Ct));

        asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_number_for_a_name_is_judged_as_the_address_it_is_and_not_looked_up()
    {
        var asked = new List<string>();
        var guard = Guard(Strict, _ => throw new InvalidOperationException("not to be asked"), asked);

        await guard.EnsureAsync("8.8.8.8", 587, Ct);

        asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task On_a_developers_machine_nothing_is_looked_at()
    {
        var asked = new List<string>();
        var guard = Guard(Local, _ => [IPAddress.Loopback], asked);

        await guard.EnsureAsync("localhost", 1025, Ct);
        await guard.EnsureAsync("127.0.0.1", 1025, Ct);

        asked.ShouldBeEmpty();
    }

    [Fact]
    public void The_developers_setting_has_no_effect_on_a_production_server()
    {
        var options = Options.Create(new EmailOptions { OwnServer = new OwnServerOptions { AllowLocal = true } });

        new OwnMailServerPolicy(options, new Machine(Environments.Development)).AllowLocal.ShouldBeTrue();
        new OwnMailServerPolicy(options, new Machine(Environments.Production)).AllowLocal.ShouldBeFalse("whatever the file says, a server that is used never connects to its own network");
    }

    [Fact]
    public void The_ports_are_the_usual_ones_until_the_configuration_names_others()
    {
        var production = new Machine(Environments.Production);

        new OwnMailServerPolicy(Options.Create(new EmailOptions()), production).Ports.ShouldBe([25, 587, 2525]);
        new OwnMailServerPolicy(Options.Create(new EmailOptions { OwnServer = new OwnServerOptions { Ports = [587] } }), production).Ports.ShouldBe([587]);
        new OwnMailServerPolicy(Options.Create(new EmailOptions { OwnServer = new OwnServerOptions { Ports = [] } }), production).Ports.ShouldBe([25, 587, 2525], "an empty list is no choice");
    }

    // --- when a saved password may go on being used ---

    private static UserMailAccount Own(string host = "smtp.example.test", int port = 587, bool tls = true, string? username = "mailbox-1", string address = "sales@company.example") =>
        UserMailAccount.Create(7, new UserMailSettings(address, "Sales", username, "protected-secret", OwnServer: true, host, port, tls));

    private static UserMailSettings Next(string host = "smtp.example.test", int port = 587, bool tls = true, string? username = "mailbox-1", string address = "sales@company.example", bool own = true) =>
        new(address, "Sales", username, ProtectedPassword: null, own, host, port, tls);

    [Fact]
    public void A_new_account_uses_the_organizations_way_and_the_usual_port_with_a_secure_connection()
    {
        var account = UserMailAccount.Create(7, new UserMailSettings("sales@company.example", "Sales", null, null));

        account.OwnServer.ShouldBeFalse();
        account.Host.ShouldBeNull();
        account.Port.ShouldBe(587);
        account.UseTls.ShouldBeTrue();
    }

    [Fact]
    public void The_password_is_kept_while_it_still_goes_to_the_same_server_with_the_same_port_security_and_user_name()
    {
        var account = Own();

        account.KeepsPasswordFor(Next()).ShouldBeTrue();
        account.KeepsPasswordFor(Next(host: "SMTP.EXAMPLE.TEST ")).ShouldBeTrue("the name of a server is the same in other letters");
    }

    [Theory]
    [InlineData("smtp.other.test", 587, true, "mailbox-1")]
    [InlineData("smtp.example.test", 2525, true, "mailbox-1")]
    [InlineData("smtp.example.test", 587, false, "mailbox-1")]
    [InlineData("smtp.example.test", 587, true, "mailbox-2")]
    [InlineData("smtp.example.test", 587, true, "MAILBOX-1")]
    [InlineData("smtp.example.test", 587, true, null)]
    public void The_password_is_not_kept_when_the_place_it_goes_to_changes(string host, int port, bool tls, string? username) =>
        Own().KeepsPasswordFor(Next(host, port, tls, username)).ShouldBeFalse();

    [Fact]
    public void The_user_name_is_the_address_unless_another_is_given_and_a_new_address_is_a_new_mailbox()
    {
        var byAddress = Own(username: null);

        byAddress.KeepsPasswordFor(Next(username: null)).ShouldBeTrue();
        byAddress.KeepsPasswordFor(Next(username: "sales@company.example")).ShouldBeTrue("the same mailbox, named in the other way");
        byAddress.KeepsPasswordFor(Next(username: null, address: "other@company.example")).ShouldBeFalse("another address is another mailbox");
    }

    [Fact]
    public void Moving_between_the_organizations_way_and_a_server_of_their_own_never_carries_the_password_over()
    {
        var organizations = UserMailAccount.Create(7, new UserMailSettings("sales@company.example", "Sales", "mailbox-1", "protected-secret"));

        organizations.KeepsPasswordFor(Next(own: true)).ShouldBeFalse();
        Own().KeepsPasswordFor(Next(own: false)).ShouldBeFalse();
        organizations.KeepsPasswordFor(Next(own: false, host: "ignored.example.test", port: 22)).ShouldBeTrue("the organization's server is not the person's to point anywhere");
    }
}
