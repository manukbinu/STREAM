using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Authorization;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>What the window of a proposal sends: everything it shows, with what the test's person has changed in it.</summary>
internal sealed class ProposalForm
{
    private readonly JsonElement _from;
    private readonly List<(string Key, string Field, string? Value, string? Instead)> _words;

    private ProposalForm(JsonElement proposal)
    {
        _from = proposal;
        var shown = ProposalKit.Shown(proposal);
        ValidityDays = shown.IsNull("validityDays") ? null : shown.GetProperty("validityDays").GetInt32();
        VatPercent = ComparisonKit.Number(shown, "vatPercent");
        PaymentTerms = shown.Text("paymentTerms");
        DeliveryTerms = shown.Text("deliveryTerms");
        ContactName = shown.Text("contactName");
        Recipient = shown.Text("recipient");
        Cc = [.. shown.GetProperty("cc").EnumerateArray().Select(address => address.GetString()!)];
        Subject = shown.Text("subject");
        Text = shown.Text("body");
        Terms = [.. shown.GetProperty("terms").EnumerateArray().Select(term => (term.Text("title")!, term.Text("body")!))];
        _words = [.. shown.GetProperty("words").EnumerateArray().Select(word => (word.Text("key")!, word.Text("field")!, word.Text("value"), word.Text("instead")))];
        Stamp = shown.GetProperty("figures").Text("stamp");
    }

    public int? ValidityDays { get; set; }

    public decimal? VatPercent { get; set; }

    public string? PaymentTerms { get; set; }

    public string? DeliveryTerms { get; set; }

    public string? ContactName { get; set; }

    public string? Recipient { get; set; }

    public List<string> Cc { get; set; }

    public string? Subject { get; set; }

    /// <summary>The message of the mail.</summary>
    public string? Text { get; set; }

    public List<(string Title, string Body)> Terms { get; set; }

    public string? Stamp { get; set; }

    public uint? Version { get; set; }

    /// <summary>The person has read the warnings and wants it sent all the same.</summary>
    public bool Acknowledged { get; set; }

    /// <summary>How it is sent, when it is not by mail.</summary>
    public string? Way { get; set; }

    public static ProposalForm Of(JsonElement proposal) => new(proposal);

    /// <summary>To the customer's buyer, and valid for thirty days: then nothing is left to ask about.</summary>
    public static ProposalForm Ready(JsonElement proposal) => new(proposal) { Recipient = ProposalKit.CustomerMail, ValidityDays = 30 };

    /// <summary>Puts something else in for a part of an item, or nothing, as its box does: with what stands there otherwise.</summary>
    public ProposalForm Say(int item, string field, string? value)
    {
        var row = ProposalKit.ItemOf(_from, item);
        var offered = row.GetProperty("offered");
        var instead = field switch
        {
            "delivery_days" => offered.IsNull("deliveryDays") ? null : offered.GetProperty("deliveryDays").GetInt32().ToString(CultureInfo.InvariantCulture),
            "part_number" => offered.Text("partNumber"),
            _ => offered.Text(field),
        };
        _words.RemoveAll(word => word.Key == row.Text("key") && word.Field == field);
        _words.Add((row.Text("key")!, field, value, instead));
        return this;
    }

    public ProposalForm Unsaid()
    {
        _words.Clear();
        return this;
    }

    public ProposalForm Yes()
    {
        Acknowledged = true;
        return this;
    }

    public object Body() => new
    {
        validityDays = ValidityDays,
        vatPercent = VatPercent,
        paymentTerms = PaymentTerms,
        deliveryTerms = DeliveryTerms,
        contactName = ContactName,
        recipient = Recipient,
        cc = Cc,
        subject = Subject,
        body = Text,
        terms = Terms.Select(term => new { title = term.Title, body = term.Body }).ToArray(),
        words = _words.Select(word => new { key = word.Key, field = word.Field, value = word.Value, instead = word.Instead }).ToArray(),
        version = Version ?? _from.Version(),
        stamp = Stamp,
        acknowledgeWarnings = Acknowledged,
        way = Way,
    };
}

/// <summary>Proposals to a customer, on the company of <see cref="CostSheetKit"/> (docs/adr/0071).</summary>
internal static class ProposalKit
{
    public const string Proposals = "/api/v1/operations/proposals";
    public const string ProposalUploads = "/api/v1/operations/proposal-files";

    /// <summary>The customer's buyer, who is written to.</summary>
    public const string CustomerMail = "purchasing@gulf-gas.example";

    public const string Pdf = "application/pdf";
    public const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>What the plan's example costs, is charged and earns, in the ways an amount is written: none of it is for whoever reads a proposal, least of all the customer.</summary>
    public static readonly string[] InnerAmounts = ["2430", "2,430", "2200", "2,200", "1100", "1,100", "1180", "1,180", "243", "267.3", "14.3", "13.00"];

    public static string Page => PermissionCodes.Operations.Activity.Proposals.Proposal.Page;

    /// <summary>Everything that can be done with proposals, and nothing else.</summary>
    public static string[] Offering() => [.. QuotationKit.Records(Page), $"{Page}.send", $"{Page}.finalise", $"{Page}.reopen", $"{Page}.export", $"{Page}.print"];

    public static async Task<CostWorld> SetUpAsync(PlatformFixture platform)
    {
        var world = await CostSheetKit.SetUpAsync(platform);
        world.Buyer.Allow(Offering());
        return world;
    }

    /// <summary>The plan's example with its cost sheet approved: ten gaskets at 15.73, two valves at 1,331.00 and fifty bolts at 2.42, which is 2,940.30 dollars.</summary>
    public static async Task<(JsonElement Rfq, JsonElement Comparison, JsonElement Sheet)> ApprovedAsync(CostWorld world, string? title = null, CustomerSide? side = null)
    {
        var (rfq, comparison) = await CostSheetKit.ComparedAsync(world, title, side);
        return (rfq, comparison, await ApproveAsync(world, await CostSheetKit.CostAsync(world, rfq)));
    }

    /// <summary>Submits a cost sheet, as the plan's example or as the form says, and has it approved.</summary>
    public static async Task<JsonElement> ApproveAsync(CostWorld world, JsonElement sheet, CostSheetForm? form = null) =>
        await ComparisonKit.OkAsync(CostSheetKit.ApprovingAsync(world, await CostSheetKit.SubmitAsync(world, sheet, form)));

    public static async Task<JsonElement> OfferAsync(CostWorld world, JsonElement rfq, AdminPerson? by = null)
    {
        using var response = await (by ?? world.Buyer).PostAsync(Proposals, new { rfqId = rfq.Id() }, world.Company, world.Branch);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    /// <summary>The proposal of the plan's example as it is made, with nothing changed in it.</summary>
    public static async Task<(CostWorld World, JsonElement Rfq, JsonElement Comparison, JsonElement Sheet, JsonElement Proposal)> OfferedAsync(PlatformFixture platform)
    {
        var world = await SetUpAsync(platform);
        var (rfq, comparison, sheet) = await ApprovedAsync(world);
        return (world, rfq, comparison, sheet, await OfferAsync(world, rfq));
    }

    // ---- What can be done with one -----------------------------------------------------------------------------------------------------------

    public static string At(JsonElement proposal) => QuotationKit.At(Proposals, proposal.Id());

    public static Task<JsonElement> ProposalAsync(CostWorld world, JsonElement proposal, int? revision = null, AdminPerson? by = null) =>
        QuotationKit.ReadAsync(by ?? world.Buyer, world.Quoted, revision is { } number ? $"{At(proposal)}?revision={number.ToString(CultureInfo.InvariantCulture)}" : At(proposal));

    public static Task<HttpResponseMessage> PreviewingAsync(CostWorld world, JsonElement proposal, ProposalForm form) =>
        world.Buyer.PostAsync($"{At(proposal)}/preview", form.Body(), world.Company, world.Branch);

    public static Task<HttpResponseMessage> SavingAsync(CostWorld world, JsonElement proposal, ProposalForm form) => world.Buyer.PutAsync(At(proposal), form.Body(), world.Company, world.Branch);

    public static Task<HttpResponseMessage> SendingAsync(CostWorld world, JsonElement proposal, ProposalForm form) =>
        world.Buyer.PostAsync($"{At(proposal)}/send", form.Body(), world.Company, world.Branch);

    /// <summary>Sends it to the customer's buyer, valid for thirty days.</summary>
    public static Task<JsonElement> SendAsync(CostWorld world, JsonElement proposal, ProposalForm? form = null) => ComparisonKit.OkAsync(SendingAsync(world, proposal, form ?? ProposalForm.Ready(proposal)));

    public static Task<HttpResponseMessage> MarkingAsync(CostWorld world, JsonElement proposal, ProposalForm form) =>
        world.Buyer.PostAsync($"{At(proposal)}/mark-sent", form.Body(), world.Company, world.Branch);

    /// <summary>Says that it was put into the customer's portal, valid for thirty days: no mail is written, so none has to be set up.</summary>
    public static Task<JsonElement> MarkAsync(CostWorld world, JsonElement proposal)
    {
        var form = ProposalForm.Ready(proposal);
        form.Way = "SAP Ariba";
        return ComparisonKit.OkAsync(MarkingAsync(world, proposal, form));
    }

    public static Task<HttpResponseMessage> RevisingAsync(CostWorld world, JsonElement proposal, string? note = "Two valves more") =>
        world.Buyer.PostAsync($"{At(proposal)}/revisions", new { version = proposal.Version(), changeNote = note }, world.Company, world.Branch);

    public static Task<HttpResponseMessage> RemovingAsync(CostWorld world, JsonElement proposal, int number) =>
        world.Buyer.DeleteAsync($"{At(proposal)}/revisions/{number.ToString(CultureInfo.InvariantCulture)}?version={proposal.Version().ToString(CultureInfo.InvariantCulture)}", world.Company, world.Branch);

    public static Task<HttpResponseMessage> FinalisingAsync(CostWorld world, JsonElement proposal, string? order = null, string? date = null, long? file = null) =>
        world.Buyer.PostAsync($"{At(proposal)}/finalise", new { version = proposal.Version(), customerOrderNumber = order, customerOrderDate = date, fileId = file }, world.Company, world.Branch);

    public static Task<HttpResponseMessage> NotAcceptingAsync(CostWorld world, JsonElement proposal, string? reason) =>
        world.Buyer.PostAsync($"{At(proposal)}/not-accepted", new { version = proposal.Version(), reason }, world.Company, world.Branch);

    public static Task<HttpResponseMessage> ReopeningAsync(CostWorld world, JsonElement proposal, string? reason) =>
        world.Buyer.PostAsync($"{At(proposal)}/reopen", new { version = proposal.Version(), reason }, world.Company, world.Branch);

    // ---- Files -------------------------------------------------------------------------------------------------------------------------------

    public static async Task<HttpResponseMessage> UploadingAsync(CostWorld world, string name, byte[] content, AdminPerson? by = null)
    {
        using var client = world.Quoted.Platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, ProposalUploads);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", (by ?? world.Buyer).Token);
        request.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add(ErpHeaders.BranchId, world.Branch.ToString(CultureInfo.InvariantCulture));
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(content), "file", name }, { new StringContent("document"), "purpose" } };
        return await client.SendAsync(request, Ct);
    }

    public static async Task<JsonElement> UploadAsync(CostWorld world, string name, byte[] content, AdminPerson? by = null)
    {
        using var response = await UploadingAsync(world, name, content, by);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    public static Task<HttpResponseMessage> AddingFilesAsync(CostWorld world, JsonElement proposal, params long[] files) =>
        world.Buyer.PostAsync($"{At(proposal)}/files", new { fileIds = files }, world.Company, world.Branch);

    public static string FileAt(JsonElement proposal, JsonElement file) => QuotationKit.At($"{At(proposal)}/files", file.Id());

    /// <summary>The document as the window asks for it: with what is being typed, or as it is saved.</summary>
    public static Task<HttpResponseMessage> PreviewDocumentAsync(CostWorld world, JsonElement proposal, string format, ProposalForm? form = null, AdminPerson? by = null) =>
        (by ?? world.Buyer).PostAsync($"{At(proposal)}/document?format={format}", form?.Body(), world.Company, world.Branch);

    // ---- What it says ------------------------------------------------------------------------------------------------------------------------

    public static JsonElement Shown(JsonElement proposal) => proposal.GetProperty("shown");

    /// <summary>The figures of a proposal, or of a preview, which is nothing else.</summary>
    public static JsonElement FiguresOf(JsonElement answer) => answer.TryGetProperty("shown", out var shown) ? shown.GetProperty("figures") : answer;

    public static JsonElement[] ItemsOf(JsonElement answer) => [.. FiguresOf(answer).GetProperty("items").EnumerateArray()];

    public static JsonElement ItemOf(JsonElement answer, int number) => ItemsOf(answer).Single(item => item.GetProperty("number").GetInt32() == number);

    /// <summary>What it comes to: without VAT, the VAT, and with it.</summary>
    public static (decimal? Total, decimal? Vat, decimal? WithVat) Sums(JsonElement answer)
    {
        var figures = FiguresOf(answer);
        return (ComparisonKit.Number(figures, "total"), ComparisonKit.Number(figures, "vatAmount"), ComparisonKit.Number(figures, "totalWithVat"));
    }

    /// <summary>One row for each item: its unit price and what it comes to.</summary>
    public static (decimal? UnitPrice, decimal? Amount)[] Prices(JsonElement answer) => [.. ItemsOf(answer).Select(item => (ComparisonKit.Number(item, "unitPrice"), ComparisonKit.Number(item, "amount")))];

    public static string[] CodesOf(JsonElement answer, string list) => ComparisonKit.Codes(FiguresOf(answer).GetProperty(list));

    public static JsonElement[] FilesOf(JsonElement proposal, string? kind = null) => [.. proposal.GetProperty("files").EnumerateArray().Where(file => kind is null || file.Text("kind") == kind)];

    public static JsonElement[] MailsOf(JsonElement proposal) => [.. proposal.GetProperty("mails").EnumerateArray()];

    /// <summary>The versions, the latest first: their numbers and how far each got.</summary>
    public static (int Number, string? Sending)[] VersionsOf(JsonElement proposal) => [.. proposal.GetProperty("versions").EnumerateArray().Select(version => (version.GetProperty("number").GetInt32(), version.Text("sending")))];
}
