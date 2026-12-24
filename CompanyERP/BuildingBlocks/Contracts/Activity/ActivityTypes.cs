namespace CompanyERP.Contracts.Activity;

/// <summary>The well-known activity types. The activity log filters on these exact strings.</summary>
public static class ActivityTypes
{
    public const string Login = "Login";
    public const string Logout = "Logout";
    public const string FailedLogin = "FailedLogin";

    public const string Create = "Create";
    public const string Update = "Update";
    public const string Delete = "Delete";
    public const string Restore = "Restore";

    public const string ChangeUserRole = "ChangeUserRole";
    public const string GrantPermission = "GrantPermission";
    public const string RevokePermission = "RevokePermission";
    public const string ChangeUserStatus = "ChangeUserStatus";
    public const string ChangePassword = "ChangePassword";

    /// <summary>Somebody asked for a link to reset a forgotten password, and one was emailed to the account's address.</summary>
    public const string RequestPasswordReset = "RequestPasswordReset";

    /// <summary>An administrator set another person's password (and they must choose their own at the next sign-in).</summary>
    public const string ResetPassword = "ResetPassword";

    /// <summary>The companies and branches a person may work in were changed (the roles are <see cref="ChangeUserRole"/>).</summary>
    public const string ChangeUserAccess = "ChangeUserAccess";

    // A person chose another company, branch or financial period to work in. One entry per action, named after the outermost value that changed (the
    // company, then the branch, then the period), carrying the whole old and the whole new context, ids and names: the entry reads "from ... to ...".

    /// <summary>The company changed (and with it, possibly, the branch and the period).</summary>
    public const string ChangeActiveCompany = "ChangeActiveCompany";

    /// <summary>The company stayed, the branch changed (and with it, possibly, the period).</summary>
    public const string ChangeActiveBranch = "ChangeActiveBranch";

    /// <summary>Only the financial period changed. The entry is about that period.</summary>
    public const string ChangeActiveFinancialPeriod = "ChangeActiveFinancialPeriod";

    // The life cycle of a financial year and of a financial period (Draft, Open, Closed, Locked). The entity raises the entry itself, in the same save as the
    // change; a reopening carries its reason. A period's entry is about that period.
    public const string OpenFinancialYear = "OpenFinancialYear";
    public const string CloseFinancialYear = "CloseFinancialYear";
    public const string LockFinancialYear = "LockFinancialYear";
    public const string ReopenFinancialYear = "ReopenFinancialYear";
    public const string OpenFinancialPeriod = "OpenFinancialPeriod";
    public const string CloseFinancialPeriod = "CloseFinancialPeriod";
    public const string LockFinancialPeriod = "LockFinancialPeriod";
    public const string ReopenFinancialPeriod = "ReopenFinancialPeriod";

    // The life cycle of an RFQ after it is written: handed to the people who approve RFQs, accepted by one of them, or sent back with a reason. The entity raises the entry itself.
    public const string SubmitRfq = "SubmitRfq";
    public const string ApproveRfq = "ApproveRfq";
    public const string ReturnRfq = "ReturnRfq";

    /// <summary>An enquiry of an approved RFQ was sent to one supplier, named by its code only. The first one makes the RFQ Sent.</summary>
    public const string SendRfq = "SendRfq";

    // What suppliers quote for an RFQ: a reply was read in the mailbox and filed, somebody looked at it, a revision went out. A supplier is named by its code only, and no price is.
    public const string ReceiveSupplierQuotation = "ReceiveSupplierQuotation";
    public const string CheckSupplierQuotation = "CheckSupplierQuotation";
    public const string SendSupplierRevision = "SendSupplierRevision";

    // The suppliers' prices for an RFQ side by side: every item was settled, or the comparison was taken back to be changed. Suppliers are named by their codes only, and no price is said.
    public const string CompletePriceComparison = "CompletePriceComparison";
    public const string ReopenPriceComparison = "ReopenPriceComparison";

    // What the customer is asked for the items of an RFQ: handed to the people who approve cost sheets, accepted by one of them, sent back, or taken back to be changed. No amount, percentage or reason is said.
    public const string SubmitCostSheet = "SubmitCostSheet";
    public const string ApproveCostSheet = "ApproveCostSheet";
    public const string ReturnCostSheet = "ReturnCostSheet";
    public const string ReopenCostSheet = "ReopenCostSheet";

    // What the customer is offered: sent, answered, started again as a revision, and how it ended (the price comparison and the cost sheet say that they are locked with it). No price, address, mail or reason
    // is said.
    public const string SendProposal = "SendProposal";
    public const string ReceiveProposalReply = "ReceiveProposalReply";
    public const string ReviseProposal = "ReviseProposal";
    public const string FinaliseProposal = "FinaliseProposal";
    public const string NotAcceptProposal = "NotAcceptProposal";
    public const string ReopenProposal = "ReopenProposal";

    /// <summary>A company, branch, financial year or period, user or role was switched on or off.</summary>
    public const string ChangeStatus = "ChangeStatus";

    public const string ModifyCompany = "ModifyCompany";
    public const string ModifyBranch = "ModifyBranch";
    public const string ModifyUser = "ModifyUser";
    public const string ModifySettings = "ModifySettings";

    public const string SecurityAlert = "SecurityAlert";
    public const string SystemEvent = "SystemEvent";

    /// <summary>Every well-known type, as the Activity Log screen offers them to filter by (read from the constants above, so a new one cannot be forgotten).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        .. typeof(ActivityTypes)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(field => field is { IsLiteral: true, IsInitOnly: false } && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Order(StringComparer.Ordinal),
    ];
}

/// <summary>Where a service's outbox sends events. The name is the key under <c>Outbox:Destinations</c> in configuration.</summary>
public static class OutboxDestinations
{
    public const string Audit = "audit";

    /// <summary>Identity, which keeps a copy of the companies and branches (Administration sends it every change).</summary>
    public const string Identity = "identity";
}

/// <summary>Internal (service-to-service) routes. They exist only on a service's loopback port and need an API key.</summary>
public static class InternalRoutes
{
    public const string ActivityEvents = "/internal/v1/activity-events";

    /// <summary>The Audit service's endpoint for the backlog every service reports about its own outbox (<see cref="SourceStatusReport"/>).</summary>
    public const string SourceStatus = "/internal/v1/source-status";

    /// <summary>
    /// A service's endpoint that puts its parked outbox events back in the queue and answers how many it put back. It exists on every service that has an outbox
    /// (Identity, Administration); <c>scripts/ops/requeue-outbox.sh</c> calls it.
    /// </summary>
    public const string OutboxRequeue = "/internal/v1/outbox/requeue";

    /// <summary>Identity's endpoint for the companies and branches Administration sends (<see cref="Organization.OrgChangedBatch"/>).</summary>
    public const string OrgEvents = "/internal/v1/org-events";

    /// <summary>Administration's endpoint that sends every company and branch again as <see cref="Organization.OrgChangeKind.Synced"/>: how Identity's copy is rebuilt.</summary>
    public const string OrgRepublish = "/internal/v1/org/republish";

    /// <summary>Identity's discovery document: where to find the keys that sign access tokens. Every service reads it.</summary>
    public const string OpenIdConfiguration = "/internal/v1/auth/openid-configuration";

    /// <summary>The public halves of Identity's signing keys, as a JSON Web Key Set.</summary>
    public const string Jwks = "/internal/v1/auth/jwks";

    /// <summary>A user's security snapshot: <c>GET {SecuritySnapshots}/{userId}</c>.</summary>
    public const string SecuritySnapshots = "/internal/v1/security/snapshots";

    /// <summary>The change feed: <c>GET {SecurityChanges}?after={cursor}</c>. Without a cursor it only returns the current one.</summary>
    public const string SecurityChanges = "/internal/v1/security/changes";

    /// <summary>The roles that are switched on, by id, code and name (<see cref="Security.RoleOption"/>): what a service that addresses work to a role offers to choose from.</summary>
    public const string Roles = "/internal/v1/roles";

    /// <summary>Identity's endpoint that sends one email as a person, with the mail account that person set up (<see cref="Mail.SendMailRequest"/>).</summary>
    public const string MailSend = "/internal/v1/mail/send";

    /// <summary>Which mailbox is the organization's, and whether it can be sent from and read (<see cref="Mail.OrganizationMailbox"/>).</summary>
    public const string OrganizationMailbox = "/internal/v1/mail/organization";

    /// <summary>Reads what has come to the organization's mailbox (<see cref="Mail.ReadMailboxRequest"/>).</summary>
    public const string OrganizationMessages = "/internal/v1/mail/organization/messages";

    /// <summary>The bytes of one file of one mail (<see cref="Mail.MailboxAttachmentRequest"/>).</summary>
    public const string OrganizationAttachment = "/internal/v1/mail/organization/attachment";
}

/// <summary>The names of the HTTP clients a service asks the factory for, so that the one that registers a client and the one that uses it cannot disagree.</summary>
public static class InternalClients
{
    /// <summary>Identity's internal port, with the key the services share.</summary>
    public const string Identity = "identity-internal";
}
