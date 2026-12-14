using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyERP.Administration.Domain.Operations.Reading;
using CompanyERP.Administration.Infrastructure.Documents;
using CompanyERP.Contracts;
using CompanyERP.Contracts.Authorization;
using CompanyERP.Services.IntegrationTests.Support;

namespace CompanyERP.Services.IntegrationTests;

/// <summary>
/// The product groups of Procurement (<c>/api/v1/procurement/product-groups</c>) through real HTTP, on the real database: main groups, sub groups and product groups in one list, which belong to
/// the company and not to a branch; and the loading of a customer's list of them from an Excel file, which is checked first and then saved all or nothing. The groups and the lists are made up.
/// </summary>
[Collection(SharedPlatform.Name)]
public sealed class ProductGroupsTests(PlatformFixture platform)
{
    private const string Groups = "/api/v1/procurement/product-groups";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string Pdf = "application/pdf";

    private static readonly string Page = PermissionCodes.Procurement.Basic.ProductGroups.ProductGroup.Page;

    private static string[] Rights(params string[] actions) => [.. actions.Select(action => $"{Page}.{action}")];

    private static string[] Everything() => Rights("view", "create", "edit", "delete", "restore", "export", "print");

    private sealed record World(AdminPerson Person, long Company);

    private async Task<World> SetUpAsync(params string[] rights)
    {
        var person = await AdminPerson.ManagerAsync(platform, rights.Length == 0 ? Everything() : rights);
        var company = (await person.MakeCompanyAsync()).Id();
        person.UseCompany(company);
        return new World(person, company);
    }

    private static string At(long id) => $"{Groups}/{id.ToString(CultureInfo.InvariantCulture)}";

    private static bool IsNull(JsonElement record, string name) => !record.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null;

    private static async Task<JsonElement> AddAsync(World world, string level, string number, string description, long? parent = null, bool active = true)
    {
        using var response = await world.Person.PostAsync(Groups, new { level, number, description, parentId = parent, isActive = active }, world.Company);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> RefusedAddAsync(World world, object body, HttpStatusCode status, string code)
    {
        using var response = await world.Person.PostAsync(Groups, body, world.Company);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<JsonElement> SaveAsync(World world, JsonElement group, object body)
    {
        using var response = await world.Person.PutAsync(At(group.Id()), body, world.Company);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<JsonElement> RefusedSaveAsync(World world, JsonElement group, object body, HttpStatusCode status, string code)
    {
        using var response = await world.Person.PutAsync(At(group.Id()), body, world.Company);
        return await response.ProblemAsync(status, code);
    }

    private static async Task<JsonElement> PostAsync(World world, string url)
    {
        using var response = await world.Person.PostAsync(url, null, world.Company);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task DeleteAsync(World world, JsonElement group)
    {
        using var response = await world.Person.DeleteAsync(At(group.Id()), world.Company);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<JsonElement> GetAsync(World world, string url)
    {
        using var response = await world.Person.GetAsync(url, world.Company);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static async Task<List<JsonElement>> ListAsync(World world, string query = "")
    {
        var body = await GetAsync(world, $"{Groups}?pageSize=200{(query.Length == 0 ? string.Empty : "&" + query)}");
        return [.. body.GetProperty("items").EnumerateArray()];
    }

    private static async Task<List<string>> NumbersAsync(World world, string query = "") => [.. (await ListAsync(world, query)).Select(group => group.Text("number")!)];

    private static async Task<List<JsonElement>> OptionsAsync(World world, string query = "")
    {
        var body = await GetAsync(world, $"{Groups}/options{(query.Length == 0 ? string.Empty : "?" + query)}");
        return [.. body.EnumerateArray()];
    }

    /// <summary>The three kinds under one another: main 10, sub 1010, product 101010, and a second main group with a sub group of its own.</summary>
    private sealed record Tree(JsonElement Main, JsonElement Sub, JsonElement Product, JsonElement OtherMain, JsonElement OtherSub);

    private static async Task<Tree> TreeAsync(World world)
    {
        var main = await AddAsync(world, "main", "10", "Hand tools");
        var sub = await AddAsync(world, "sub", "1010", "Wrenches", main.Id());
        var product = await AddAsync(world, "product", "101010", "Open end spanners", sub.Id());
        var otherMain = await AddAsync(world, "main", "20", "Power tools");
        var otherSub = await AddAsync(world, "sub", "2010", "Drills", otherMain.Id());
        return new Tree(main, sub, product, otherMain, otherSub);
    }

    // ---- the list ---------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_three_kinds_are_added_each_under_the_right_kind_and_every_group_is_shown_with_the_groups_above_it()
    {
        var world = await SetUpAsync();
        var tree = await TreeAsync(world);

        tree.Main.Text("level").ShouldBe("main");
        (IsNull(tree.Main, "parentId") && IsNull(tree.Main, "mainGroup") && IsNull(tree.Main, "subGroup")).ShouldBeTrue("a main group sits under nothing");

        tree.Sub.Text("level").ShouldBe("sub");
        tree.Sub.GetProperty("parentId").GetInt64().ShouldBe(tree.Main.Id());
        tree.Sub.GetProperty("mainGroup").Text("number").ShouldBe("10");
        tree.Sub.GetProperty("mainGroup").Text("description").ShouldBe("Hand tools");
        IsNull(tree.Sub, "subGroup").ShouldBeTrue();

        tree.Product.Text("level").ShouldBe("product");
        tree.Product.GetProperty("parentId").GetInt64().ShouldBe(tree.Sub.Id());
        tree.Product.GetProperty("subGroup").Text("number").ShouldBe("1010");
        tree.Product.GetProperty("mainGroup").Text("number").ShouldBe("10");
        tree.Product.GetProperty("isActive").GetBoolean().ShouldBeTrue();

        (await GetAsync(world, At(tree.Product.Id()))).ShouldBeTheSameRecordAs(tree.Product);
    }

    [Fact]
    public async Task The_list_is_in_number_order_which_puts_every_group_above_the_groups_that_sit_under_it_and_can_be_sorted_searched_and_filtered()
    {
        var world = await SetUpAsync();
        var tree = await TreeAsync(world);

        (await NumbersAsync(world)).ShouldBe(["10", "1010", "101010", "20", "2010"]);
        (await NumbersAsync(world, "sortBy=number&sortDirection=desc")).ShouldBe(["2010", "20", "101010", "1010", "10"]);
        (await NumbersAsync(world, "sortBy=description")).ShouldBe(["2010", "10", "101010", "20", "1010"], "Drills, Hand tools, Open end spanners, Power tools, Wrenches");
        (await NumbersAsync(world, "sortBy=level")).ShouldBe(["10", "20", "1010", "2010", "101010"], "main groups, then sub groups, then product groups, each by number");

        (await NumbersAsync(world, "search=spanner")).ShouldBe(["101010"]);
        (await NumbersAsync(world, "search=1010")).ShouldBe(["1010", "101010"], "a number is searched for inside the number");
        (await NumbersAsync(world, "search=%")).ShouldBeEmpty("what is typed in the search box is only ever text");

        (await NumbersAsync(world, "level=main")).ShouldBe(["10", "20"]);
        (await NumbersAsync(world, "level=sub")).ShouldBe(["1010", "2010"]);
        (await NumbersAsync(world, "level=product")).ShouldBe(["101010"]);
        (await NumbersAsync(world, "level=all")).Count.ShouldBe(5);

        (await NumbersAsync(world, $"mainGroupId={tree.Main.Id()}")).ShouldBe(["10", "1010", "101010"], "the main group and everything under it");
        (await NumbersAsync(world, $"mainGroupId={tree.OtherMain.Id()}")).ShouldBe(["20", "2010"]);
        (await NumbersAsync(world, $"mainGroupId={tree.Main.Id()}&level=sub")).ShouldBe(["1010"]);

        using var unknown = await world.Person.GetAsync($"{Groups}?level=bogus", world.Company);
        var problem = await unknown.ProblemAsync(HttpStatusCode.BadRequest, "validation_failed");
        problem.FieldErrors("level").ShouldNotBeEmpty();
    }

    [Fact]
    public async Task The_list_is_paged_and_says_how_many_rows_there_are()
    {
        var world = await SetUpAsync();
        var main = await AddAsync(world, "main", "10", "Hand tools");
        foreach (var number in new[] { "1010", "1020", "1030" })
        {
            await AddAsync(world, "sub", number, $"Sub group {number}", main.Id());
        }

        var page = await GetAsync(world, $"{Groups}?pageSize=2&page=2");
        page.GetProperty("totalCount").GetInt64().ShouldBe(4);
        page.GetProperty("items").EnumerateArray().Select(group => group.Text("number")).ShouldBe(["1020", "1030"]);
    }

    // ---- what a group sits under ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_group_sits_under_a_group_of_the_right_kind_that_exists_and_is_offered_and_a_main_group_under_nothing()
    {
        var world = await SetUpAsync();
        var tree = await TreeAsync(world);

        // Where something is needed, or where nothing is allowed: the form's own mistake, said beside the field.
        var noParent = await RefusedAddAsync(world, new { level = "sub", number = "1011", description = "Pliers", parentId = (long?)null }, HttpStatusCode.BadRequest, "validation_failed");
        noParent.FieldErrors("parentId").ShouldBe(["Choose the main group."]);
        var noProduct = await RefusedAddAsync(world, new { level = "product", number = "101011", description = "Cutters" }, HttpStatusCode.BadRequest, "validation_failed");
        noProduct.FieldErrors("parentId").ShouldBe(["Choose the sub group."]);
        var mainWithParent = await RefusedAddAsync(world, new { level = "main", number = "30", description = "Other", parentId = tree.Main.Id() }, HttpStatusCode.BadRequest, "validation_failed");
        mainWithParent.FieldErrors("parentId").ShouldBe(["A main group sits under no other group."]);
        var noLevel = await RefusedAddAsync(world, new { level = "bogus", number = "30", description = "Other" }, HttpStatusCode.BadRequest, "validation_failed");
        noLevel.FieldErrors("level").ShouldNotBeEmpty();

        // A group that is the wrong kind, or is not there.
        var wrongKind = await RefusedAddAsync(world, new { level = "sub", number = "1011", description = "Pliers", parentId = tree.Sub.Id() }, HttpStatusCode.BadRequest, "product_group.parent_unavailable");
        wrongKind.FieldErrors("parentId").ShouldBe(["This main group cannot be chosen."]);
        await RefusedAddAsync(world, new { level = "product", number = "101011", description = "Cutters", parentId = tree.Main.Id() }, HttpStatusCode.BadRequest, "product_group.parent_unavailable");
        await RefusedAddAsync(world, new { level = "product", number = "101011", description = "Cutters", parentId = tree.Product.Id() }, HttpStatusCode.BadRequest, "product_group.parent_unavailable");
        await RefusedAddAsync(world, new { level = "sub", number = "1011", description = "Pliers", parentId = 123_456_789L }, HttpStatusCode.BadRequest, "product_group.parent_unavailable");

        (await NumbersAsync(world)).Count.ShouldBe(5, "nothing was added");
    }

    [Fact]
    public async Task A_number_and_a_description_are_tidied_and_must_fit()
    {
        var world = await SetUpAsync();

        var added = await AddAsync(world, "main", "  ab  12 ", "  Hand \t tools  ");
        added.Text("number").ShouldBe("ab 12");
        added.Text("description").ShouldBe("Hand tools");

        (await RefusedAddAsync(world, new { level = "main", number = "  ", description = "x" }, HttpStatusCode.BadRequest, "validation_failed")).FieldErrors("number").ShouldBe(["Enter the number."]);
        (await RefusedAddAsync(world, new { level = "main", number = new string('9', 21), description = "x" }, HttpStatusCode.BadRequest, "validation_failed")).FieldErrors("number").ShouldNotBeEmpty();
        (await RefusedAddAsync(world, new { level = "main", number = "11", description = " " }, HttpStatusCode.BadRequest, "validation_failed")).FieldErrors("description").ShouldBe(["Enter the description."]);
        (await RefusedAddAsync(world, new { level = "main", number = "11", description = new string('x', 501) }, HttpStatusCode.BadRequest, "validation_failed")).FieldErrors("description").ShouldNotBeEmpty();
        await AddAsync(world, "main", new string('9', 20), new string('x', 500));
    }

    [Fact]
    public async Task A_number_is_one_group_of_the_company_whatever_its_kind_and_a_deleted_groups_number_is_free_again()
    {
        var world = await SetUpAsync();
        var main = await AddAsync(world, "main", "AB1", "Hand tools");

        // The same number, whatever its case or spacing and whatever the kind: the same group.
        (await RefusedAddAsync(world, new { level = "main", number = " ab1 ", description = "Another" }, HttpStatusCode.Conflict, "product_group.number_taken")).FieldErrors("number").ShouldNotBeEmpty();
        await RefusedAddAsync(world, new { level = "sub", number = "AB1", description = "Another", parentId = main.Id() }, HttpStatusCode.Conflict, "product_group.number_taken");

        await DeleteAsync(world, main);
        var again = await AddAsync(world, "main", "AB1", "A second group of that number");

        // The deleted one cannot come back while its number belongs to another.
        using var restore = await world.Person.PostAsync($"{At(main.Id())}/restore", null, world.Company);
        await restore.ProblemAsync(HttpStatusCode.Conflict, "product_group.number_taken");
        (await NumbersAsync(world)).ShouldBe(["AB1"]);
        again.Text("description").ShouldBe("A second group of that number");
    }

    [Fact]
    public async Task What_a_group_is_never_changes_and_it_can_be_given_another_description_number_or_group_above_it()
    {
        var world = await SetUpAsync();
        var tree = await TreeAsync(world);

        // Its kind is not for the form to change: delete it and add it again.
        var fixedKind = await RefusedSaveAsync(world, tree.Sub, new { level = "main", number = "1010", description = "Wrenches", isActive = true, version = tree.Sub.Version() }, HttpStatusCode.BadRequest, "product_group.level_fixed");
        fixedKind.FieldErrors("level").ShouldNotBeEmpty();

        // Where it sits can change, to a group of the right kind that is offered.
        var moved = await SaveAsync(world, tree.Sub, new { level = "sub", number = "1010", description = "Wrenches and spanners", parentId = tree.OtherMain.Id(), isActive = true, version = tree.Sub.Version() });
        moved.Text("description").ShouldBe("Wrenches and spanners");
        moved.GetProperty("parentId").GetInt64().ShouldBe(tree.OtherMain.Id());
        moved.GetProperty("mainGroup").Text("number").ShouldBe("20");
        (await GetAsync(world, At(tree.Product.Id()))).GetProperty("mainGroup").Text("number").ShouldBe("20", "what sits under a group moves with it");

        await RefusedSaveAsync(world, moved, new { level = "sub", number = "1010", description = "Wrenches", parentId = tree.Product.Id(), isActive = true, version = moved.Version() }, HttpStatusCode.BadRequest, "product_group.parent_unavailable");
        await RefusedSaveAsync(world, moved, new { level = "sub", number = "1010", description = "Wrenches", parentId = (long?)null, isActive = true, version = moved.Version() }, HttpStatusCode.BadRequest, "validation_failed");

        // A new number, but never one that is taken; a form that is out of date is told so.
        var renumbered = await SaveAsync(world, moved, new { level = "sub", number = "1015", description = "Wrenches and spanners", parentId = tree.OtherMain.Id(), isActive = true, version = moved.Version() });
        renumbered.Text("number").ShouldBe("1015");
        await RefusedSaveAsync(world, renumbered, new { level = "sub", number = "2010", description = "Wrenches", parentId = tree.OtherMain.Id(), isActive = true, version = renumbered.Version() }, HttpStatusCode.Conflict, "product_group.number_taken");
        await RefusedSaveAsync(world, renumbered, new { level = "sub", number = "1015", description = "Late", parentId = tree.OtherMain.Id(), isActive = true, version = moved.Version() }, HttpStatusCode.Conflict, "conflict.stale_record");
    }

    // ---- switching off, deleting, bringing back --------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_group_that_is_switched_off_is_not_offered_and_cannot_be_chosen_but_what_sits_under_it_keeps_it()
    {
        var world = await SetUpAsync();
        var tree = await TreeAsync(world);

        var off = await PostAsync(world, $"{At(tree.Main.Id())}/deactivate");
        off.GetProperty("isActive").GetBoolean().ShouldBeFalse();

        (await OptionsAsync(world, "level=main")).Select(option => option.Text("number")).ShouldBe(["20"]);
        (await NumbersAsync(world, "status=inactive")).ShouldBe(["10"]);
        (await NumbersAsync(world, "status=active")).ShouldBe(["1010", "101010", "20", "2010"]);

        await RefusedAddAsync(world, new { level = "sub", number = "1011", description = "Pliers", parentId = tree.Main.Id() }, HttpStatusCode.BadRequest, "product_group.parent_unavailable");

        // The sub group that sat under it is still under it, and can be changed there.
        var kept = await SaveAsync(world, tree.Sub, new { level = "sub", number = "1010", description = "Wrenches, all kinds", parentId = tree.Main.Id(), isActive = true, version = tree.Sub.Version() });
        kept.GetProperty("parentId").GetInt64().ShouldBe(tree.Main.Id());

        (await PostAsync(world, $"{At(tree.Main.Id())}/activate")).GetProperty("isActive").GetBoolean().ShouldBeTrue();
        await AddAsync(world, "sub", "1011", "Pliers", tree.Main.Id());
    }

    [Fact]
    public async Task A_group_with_groups_under_it_cannot_be_deleted_and_comes_back_only_when_the_group_above_it_has_come_back()
    {
        var world = await SetUpAsync();
        var tree = await TreeAsync(world);

        foreach (var group in new[] { tree.Main, tree.Sub })
        {
            using var refused = await world.Person.DeleteAsync(At(group.Id()), world.Company);
            await refused.ProblemAsync(HttpStatusCode.Conflict, "product_group.in_use");
        }

        await DeleteAsync(world, tree.Product);
        await DeleteAsync(world, tree.Sub);
        await DeleteAsync(world, tree.Main);
        (await NumbersAsync(world)).ShouldBe(["20", "2010"]);
        (await NumbersAsync(world, "status=deleted")).ShouldBe(["10", "1010", "101010"]);
        (await GetAsync(world, $"{At(tree.Product.Id())}?includeDeleted=true")).GetProperty("isDeleted").GetBoolean().ShouldBeTrue();
        using (var gone = await world.Person.GetAsync(At(tree.Product.Id()), world.Company))
        {
            await gone.ProblemAsync(HttpStatusCode.NotFound, "product_group.not_found");
        }

        // What sat under a group that is deleted is not brought back first.
        using (var early = await world.Person.PostAsync($"{At(tree.Product.Id())}/restore", null, world.Company))
        {
            await early.ProblemAsync(HttpStatusCode.Conflict, "product_group.parent_deleted");
        }

        foreach (var group in new[] { tree.Main, tree.Sub, tree.Product })
        {
            (await PostAsync(world, $"{At(group.Id())}/restore")).GetProperty("isDeleted").GetBoolean().ShouldBeFalse();
        }

        (await NumbersAsync(world)).ShouldBe(["10", "1010", "101010", "20", "2010"]);
        (await GetAsync(world, At(tree.Product.Id()))).GetProperty("mainGroup").Text("number").ShouldBe("10");
    }

    [Fact]
    public async Task A_group_is_still_named_by_the_group_above_it_when_that_has_been_switched_off()
    {
        var world = await SetUpAsync();
        var tree = await TreeAsync(world);
        await PostAsync(world, $"{At(tree.Main.Id())}/deactivate");

        var listed = (await ListAsync(world, "level=sub")).Single(group => group.Text("number") == "1010");
        listed.GetProperty("mainGroup").Text("number").ShouldBe("10");
        listed.GetProperty("mainGroup").Text("description").ShouldBe("Hand tools");
    }

    // ---- the dropdowns ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_dropdowns_offer_the_active_groups_of_a_kind_by_number_and_a_sub_group_names_its_main_group()
    {
        var world = await SetUpAsync();
        var tree = await TreeAsync(world);
        await AddAsync(world, "sub", "1005", "Pliers", tree.Main.Id(), active: false);

        (await OptionsAsync(world, "level=main")).Select(option => option.Text("number")).ShouldBe(["10", "20"]);
        var subs = await OptionsAsync(world, "level=sub");
        subs.Select(option => option.Text("number")).ShouldBe(["1010", "2010"], "the one that is switched off is not offered");
        subs.Select(option => option.GetProperty("mainGroup").Text("number")).ShouldBe(["10", "20"]);
        (await OptionsAsync(world, "level=product")).Select(option => option.Text("number")).ShouldBe(["101010"]);
        (await OptionsAsync(world)).Select(option => option.Text("number")).ShouldBe(["10", "1010", "20", "2010"], "by default the kinds another group can sit under");
    }

    // ---- who may do what, and whose they are -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_a_person_may_do_with_the_product_groups_is_what_they_were_given_and_the_dropdowns_are_open_to_anybody_signed_in()
    {
        var world = await SetUpAsync();
        var tree = await TreeAsync(world);

        var reader = await AdminPerson.CreateAsync(platform);
        reader.UseCompany(world.Company);
        foreach (var url in new[] { Groups, At(tree.Main.Id()) })
        {
            using var list = await reader.GetAsync(url, world.Company);
            await list.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using (var refused = await reader.PostAsync(Groups, new { level = "main", number = "30", description = "Other" }, world.Company))
        {
            await refused.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using (var options = await reader.GetAsync($"{Groups}/options?level=main", world.Company))
        {
            options.StatusCode.ShouldBe(HttpStatusCode.OK, "whoever fills in a form needs the dropdown");
        }

        // Seeing is not changing, nor printing, nor exporting, nor loading a list.
        reader.Allow(Rights("view"));
        using (var seen = await reader.GetAsync(Groups, world.Company))
        {
            seen.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        foreach (var url in new[] { $"{Groups}/export?format=xlsx", $"{Groups}/print" })
        {
            using var response = await reader.GetAsync(url, world.Company);
            await response.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using (var changed = await reader.PutAsync(At(tree.Main.Id()), new { level = "main", number = "10", description = "Other", isActive = true, version = tree.Main.Version() }, world.Company))
        {
            await changed.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using (var deleted = await reader.DeleteAsync(At(tree.OtherSub.Id()), world.Company))
        {
            await deleted.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }

        using (var loaded = await SendImportAsync(reader, world, List(Head, Line(30, null, "30", "Other tools", "MG")), "list.xlsx", commit: false))
        {
            await loaded.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
        }
    }

    [Fact]
    public async Task The_groups_belong_to_the_company_so_no_branch_is_needed_and_another_company_never_sees_them()
    {
        var world = await SetUpAsync();
        var tree = await TreeAsync(world);

        var other = await AdminPerson.ManagerAsync(platform, Everything());
        var otherCompany = (await other.MakeCompanyAsync()).Id();
        other.UseCompany(otherCompany);
        var theirs = new World(other, otherCompany);

        (await NumbersAsync(theirs)).ShouldBeEmpty();
        using (var foreign = await other.GetAsync(At(tree.Main.Id()), otherCompany))
        {
            await foreign.ProblemAsync(HttpStatusCode.NotFound, "product_group.not_found");
        }

        // A number is one group of a company, not of everybody, and a group of one company cannot sit under another's.
        var same = await AddAsync(theirs, "main", "10", "Their hand tools");
        same.Id().ShouldNotBe(tree.Main.Id());
        await RefusedAddAsync(theirs, new { level = "sub", number = "1010", description = "Wrenches", parentId = tree.Main.Id() }, HttpStatusCode.BadRequest, "product_group.parent_unavailable");

        // Another company's header is refused for somebody who was not given it.
        using var strange = await world.Person.GetAsync(Groups, otherCompany);
        await strange.ProblemAsync(HttpStatusCode.Forbidden, "context.company_not_authorized");
    }

    // ---- print and export ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_comes_out_as_a_file_in_the_words_of_the_screen_with_its_filter_and_sort_and_prints_as_a_pdf()
    {
        var world = await SetUpAsync();
        var tree = await TreeAsync(world);
        await PostAsync(world, $"{At(tree.OtherSub.Id())}/deactivate");

        using var response = await world.Person.GetAsync($"{Groups}/export?format=xlsx&sortBy=number", world.Company);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        response.Content.Headers.ContentType?.MediaType.ShouldBe(Xlsx);
        response.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("attachment");
        var bytes = await response.Content.ReadAsByteArrayAsync(Ct);
        var (headings, rows) = Table(await LoadAsync("groups.xlsx", bytes), "Number");

        headings.ShouldBe(["Number", "Description", "Type", "Main group", "Sub group", "Status"]);
        rows.ShouldBe(
        [
            ["10", "Hand tools", "Main group", string.Empty, string.Empty, "Active"],
            ["1010", "Wrenches", "Sub group", "10", string.Empty, "Active"],
            ["101010", "Open end spanners", "Product group", "10", "1010", "Active"],
            ["20", "Power tools", "Main group", string.Empty, string.Empty, "Active"],
            ["2010", "Drills", "Sub group", "20", string.Empty, "Inactive"],
        ]);

        using var filtered = await world.Person.GetAsync($"{Groups}/export?format=xlsx&level=sub&status=inactive", world.Company);
        var (_, only) = Table(await LoadAsync("groups.xlsx", await filtered.Content.ReadAsByteArrayAsync(Ct)), "Number");
        only.Select(row => row[0]).ShouldBe(["2010"], "the filters of the screen are kept");

        using var print = await world.Person.GetAsync($"{Groups}/print?level=main", world.Company);
        print.StatusCode.ShouldBe(HttpStatusCode.OK, await print.Content.ReadAsStringAsync(Ct));
        print.Content.Headers.ContentType?.MediaType.ShouldBe(Pdf);
        print.Content.Headers.ContentDisposition.ShouldBeNull("inline: the browser shows it, and prints from there");
        var printed = await LoadPdfAsync(await print.Content.ReadAsByteArrayAsync(Ct));
        string.Join('\n', printed.Pages.SelectMany(page => page.Lines)).ShouldContain("Hand tools");
    }

    // ---- the activity log -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task What_changes_a_group_is_in_the_activity_log_under_procurement_basic_by_its_number_and_description()
    {
        var world = await SetUpAsync();

        JsonElement main = default;
        var added = (await ActivityWatch.DuringAsync(platform, async () => main = await AddAsync(world, "main", "10", "Hand tools"))).ShouldHaveSingleItem();
        (added.Type, added.Module, added.Section, added.Entity, added.RecordId).ShouldBe(("Create", "Procurement", "Basic", "ProductGroup", ActivityWatch.Id(main.Id())));
        added.CompanyId.ShouldBe(world.Company);
        added.Label("record").ShouldBe("10 Hand tools");

        var off = (await ActivityWatch.DuringAsync(platform, async () => await PostAsync(world, $"{At(main.Id())}/deactivate"))).ShouldHaveSingleItem();
        (off.Type, off.Entity).ShouldBe(("ChangeStatus", "ProductGroup"));
        off.Description.ShouldBe("Deactivated Main group '10 Hand tools'");
    }

    // ---- loading a customer's list ---------------------------------------------------------------------------------------------------------

    private static object?[] Head => ["MG", "SG", "PG No.", "PG DESCRIPTION", "PG"];

    private static object?[] Line(object? mainGroup, object? subGroup, string number, string description, string kind) => [mainGroup, subGroup, number, description, kind];

    /// <summary>A workbook of one sheet, as the customer's list is: the group columns are number cells, the group's own number is text.</summary>
    private static byte[] List(params object?[][] rows) => SampleFiles.Xlsx(("Groups", [.. rows.Select(row => (IReadOnlyList<object?>)row)]));

    private static object?[][] Hand() =>
    [
        Head,
        Line(10, null, "10", "Hand tools", "MG"),
        Line(10, 1010, "1010", "Wrenches", "SG"),
        Line(10, 1010, "101010", "Open end spanners", "PG"),
        Line(10, 1010, "101020", "Socket sets", "PG"),
        Line(10, 1020, "1020", "Pliers", "SG"),
        Line(10, 1020, "102010", "Cutters", "PG"),
        Line(20, null, "20", "Power tools", "MG"),
        Line(20, 2010, "2010", "Drills", "SG"),
        Line(20, 2010, "201010", "Hammer drills", "PG"),
    ];

    private async Task<HttpResponseMessage> SendImportAsync(AdminPerson person, World world, byte[] content, string name, bool commit)
    {
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Groups}/import?commit={(commit ? "true" : "false")}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", person.Token);
        request.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(content), "file", name } };
        return await client.SendAsync(request, Ct);
    }

    private async Task<JsonElement> ImportAsync(World world, byte[] content, bool commit, string name = "list.xlsx")
    {
        using var response = await SendImportAsync(world.Person, world, content, name, commit);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.ReadJsonAsync();
    }

    private static (int Read, int Added, int Changed, int Unchanged, int Refused, int NotInFile) Counts(JsonElement result) =>
        (result.GetProperty("rowsRead").GetInt32(), result.GetProperty("added").GetInt32(), result.GetProperty("changed").GetInt32(), result.GetProperty("unchanged").GetInt32(),
            result.GetProperty("refused").GetInt32(), result.GetProperty("notInFile").GetInt32());

    private static string[] RemarkCodes(JsonElement result) => [.. result.GetProperty("remarks").EnumerateArray().Select(remark => remark.Text("code")!)];

    [Fact]
    public async Task Checking_a_list_saves_nothing_and_says_what_loading_it_would_do()
    {
        var world = await SetUpAsync();

        var result = await ImportAsync(world, List(Hand()), commit: false);

        result.GetProperty("committed").GetBoolean().ShouldBeFalse();
        Counts(result).ShouldBe((9, 9, 0, 0, 0, 0));
        (result.GetProperty("main").GetInt32(), result.GetProperty("sub").GetInt32(), result.GetProperty("product").GetInt32()).ShouldBe((2, 3, 4));
        result.GetProperty("remarks").GetArrayLength().ShouldBe(0);
        result.GetProperty("remarksTotal").GetInt32().ShouldBe(0);
        (await NumbersAsync(world)).ShouldBeEmpty("a check changes nothing");

        // The same, when nothing is said about whether to save: it is a check.
        using var client = platform.Administration.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Groups}/import");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", world.Person.Token);
        request.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(List(Hand())), "file", "list.xlsx" } };
        using var response = await client.SendAsync(request, Ct);
        (await response.ReadJsonAsync()).GetProperty("committed").GetBoolean().ShouldBeFalse();
        (await NumbersAsync(world)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Loading_a_list_saves_every_group_under_the_group_its_row_names_and_loading_it_again_adds_nothing()
    {
        var world = await SetUpAsync();

        var result = await ImportAsync(world, List(Hand()), commit: true);

        result.GetProperty("committed").GetBoolean().ShouldBeTrue();
        Counts(result).ShouldBe((9, 9, 0, 0, 0, 0));
        (await NumbersAsync(world)).ShouldBe(["10", "1010", "101010", "101020", "1020", "102010", "20", "2010", "201010"]);

        var loaded = (await ListAsync(world)).ToDictionary(group => group.Text("number")!);
        loaded["10"].Text("level").ShouldBe("main");
        loaded["1020"].GetProperty("mainGroup").Text("number").ShouldBe("10");
        loaded["102010"].GetProperty("subGroup").Text("number").ShouldBe("1020");
        loaded["102010"].GetProperty("mainGroup").Text("number").ShouldBe("10");
        loaded["201010"].GetProperty("mainGroup").Text("number").ShouldBe("20");
        loaded["2010"].Text("description").ShouldBe("Drills");
        loaded.Values.ShouldAllBe(group => group.GetProperty("isActive").GetBoolean());

        var again = await ImportAsync(world, List(Hand()), commit: true);
        Counts(again).ShouldBe((9, 0, 0, 9, 0, 0), "the same list adds nothing and changes nothing");
        (await NumbersAsync(world)).Count.ShouldBe(9);
    }

    [Fact]
    public async Task A_list_with_its_rows_in_any_order_loads_the_same_because_main_groups_are_saved_before_what_sits_under_them()
    {
        var world = await SetUpAsync();
        var rows = Hand();
        var reversed = new[] { rows[0] }.Concat(Enumerable.Reverse(rows.Skip(1))).ToArray();

        var result = await ImportAsync(world, List(reversed), commit: true);

        Counts(result).ShouldBe((9, 9, 0, 0, 0, 0));
        (await ListAsync(world)).Single(group => group.Text("number") == "201010").GetProperty("subGroup").Text("number").ShouldBe("2010");
    }

    [Fact]
    public async Task A_row_whose_group_column_names_nothing_that_exists_is_placed_by_its_own_number_and_marked_to_check_and_a_row_that_cannot_be_loaded_is_reported_while_the_rest_go_in()
    {
        var world = await SetUpAsync();
        var rows = Hand().Concat(
        [
            Line(10, 9999, "102020", "Strippers", "PG"),
            Line(10, 1010, "101030", string.Empty, "PG"),
            Line(10, 1010, "101040", "Mystery", "XX"),
            Line(30, 3010, "301010", "Orphan", "PG"),
            Line(10, 1010, "101010", "Said again, differently", "PG"),
        ]).ToArray();

        var checkedFirst = await ImportAsync(world, List(rows), commit: false);
        var committed = await ImportAsync(world, List(rows), commit: true);

        foreach (var result in new[] { checkedFirst, committed })
        {
            Counts(result).ShouldBe((14, 10, 0, 0, 4, 0));
            RemarkCodes(result).ShouldBe(["number_twice", "parent_missing", "row_no_description", "row_unknown_kind", "parent_from_number"], ignoreOrder: true);
            result.GetProperty("remarks")[0].Text("severity").ShouldBe("warning", "the ones to look at first come first");
            result.GetProperty("remarks").EnumerateArray().Last().Text("severity").ShouldBe("check");
        }

        (await NumbersAsync(world)).ShouldContain("102020");
        (await ListAsync(world)).Single(group => group.Text("number") == "102020").GetProperty("subGroup").Text("number").ShouldBe("1020");
        (await NumbersAsync(world)).ShouldNotContain("301010");
        (await NumbersAsync(world)).Count.ShouldBe(10);
    }

    [Fact]
    public async Task A_second_list_changes_the_groups_that_differ_leaves_the_others_and_never_touches_whether_a_group_is_switched_on()
    {
        var world = await SetUpAsync();
        await ImportAsync(world, List(Hand()), commit: true);
        var held = (await ListAsync(world)).ToDictionary(group => group.Text("number")!);
        await PostAsync(world, $"{At(held["102010"].Id())}/deactivate");

        var next = new object?[][]
        {
            Head,
            Line(10, null, "10", "Hand tools", "MG"),
            Line(10, 1010, "1010", "Wrenches and spanners", "SG"),
            Line(10, 1010, "101010", "Open end spanners", "PG"),
            Line(10, 1010, "102010", "Cutters", "PG"),
            Line(30, null, "30", "Garden tools", "MG"),
        };
        var result = await ImportAsync(world, List(next), commit: true);

        Counts(result).ShouldBe((5, 1, 2, 2, 0, 5), "one added, two changed (a new description, another sub group above it), two as they were, five the list does not name");
        RemarkCodes(result).ShouldBe(["description_changes", "moves"], ignoreOrder: true);
        var after = (await ListAsync(world)).ToDictionary(group => group.Text("number")!);
        after["1010"].Text("description").ShouldBe("Wrenches and spanners");
        after["102010"].GetProperty("subGroup").Text("number").ShouldBe("1010");
        after["102010"].GetProperty("isActive").GetBoolean().ShouldBeFalse("a list does not switch a group on");
        after["20"].Text("description").ShouldBe("Power tools", "a group the list leaves out is left alone");
        after.Count.ShouldBe(10);
    }

    [Fact]
    public async Task A_group_that_was_deleted_is_made_again_by_a_list_and_one_the_company_holds_as_another_kind_is_left_out()
    {
        var world = await SetUpAsync();
        var gone = await AddAsync(world, "main", "10", "Hand tools");
        await DeleteAsync(world, gone);
        var other = await AddAsync(world, "main", "30", "Other");

        var result = await ImportAsync(world, List(Head, Line(10, null, "10", "Hand tools", "MG"), Line(30, 3010, "30", "Same number as a main group", "SG")), commit: true);

        Counts(result).ShouldBe((2, 1, 0, 0, 1, 0));
        RemarkCodes(result).ShouldBe(["number_other_kind"]);
        (await NumbersAsync(world)).ShouldBe(["10", "30"]);
        (await ListAsync(world)).Single(group => group.Text("number") == "10").Id().ShouldNotBe(gone.Id(), "a deleted group is not brought back by a list; a new one is made");
        (await ListAsync(world)).Single(group => group.Text("number") == "30").Id().ShouldBe(other.Id(), "the group the company has under that number is left as it is");
    }

    [Fact]
    public async Task Somebody_who_may_add_groups_but_not_change_them_loads_a_list_that_only_adds_and_is_told_when_it_would_change_one()
    {
        var world = await SetUpAsync();
        await AddAsync(world, "main", "10", "Hand tools");
        var adder = await AdminPerson.CreateAsync(platform, [.. Rights("view", "create")]);
        adder.UseCompany(world.Company);

        // Adds only: the group it names above it is the company's own, and is not changed.
        using (var adds = await SendImportAsync(adder, world, List(Head, Line(10, null, "10", "Hand tools", "MG"), Line(10, 1010, "1010", "Wrenches", "SG")), "list.xlsx", commit: true))
        {
            adds.StatusCode.ShouldBe(HttpStatusCode.OK, await adds.Content.ReadAsStringAsync(Ct));
        }

        (await NumbersAsync(world)).ShouldBe(["10", "1010"]);

        // Changes a group the company has: said when it is checked and when it is loaded, and nothing is saved.
        foreach (var commit in new[] { false, true })
        {
            using var changes = await SendImportAsync(adder, world, List(Head, Line(10, null, "10", "Hand tools, renamed", "MG")), "list.xlsx", commit);
            var problem = await changes.ProblemAsync(HttpStatusCode.Forbidden, "auth.permission_denied");
            problem.Text("detail")!.ShouldContain("you may not change product groups");
        }

        (await ListAsync(world)).Single(group => group.Text("number") == "10").Text("description").ShouldBe("Hand tools");
    }

    [Fact]
    public async Task A_file_that_is_not_a_list_of_product_groups_is_refused_with_why_and_nothing_is_saved()
    {
        var world = await SetUpAsync();

        // Another layout: the columns are not there.
        using (var otherLayout = await SendImportAsync(world.Person, world, List(["Item", "Quantity"], ["Valve", 1]), "items.xlsx", commit: true))
        {
            var problem = await otherLayout.ProblemAsync(HttpStatusCode.BadRequest, "product_group_import.layout_unknown");
            problem.FieldErrors("file").ShouldHaveSingleItem().ShouldContain("MG, SG, PG No., PG DESCRIPTION and PG");
        }

        // Not an Excel file at all: a PDF, text, nothing.
        using (var pdf = await SendImportAsync(world.Person, world, SampleFiles.Pdf(["MG SG PG No. PG DESCRIPTION PG"]), "list.pdf", commit: true))
        {
            var problem = await pdf.ProblemAsync(HttpStatusCode.BadRequest, "product_group_import.unsupported_type");
            problem.FieldErrors("file").ShouldHaveSingleItem().ShouldBe("Attach an Excel file (.xls or .xlsx).");
        }

        using (var text = await SendImportAsync(world.Person, world, "MG,SG,PG No.\n10,,10"u8.ToArray(), "list.xlsx", commit: true))
        {
            await text.ProblemAsync(HttpStatusCode.BadRequest, "product_group_import.unsupported_type");
        }

        using (var empty = await SendImportAsync(world.Person, world, [], "list.xlsx", commit: true))
        {
            await empty.ProblemAsync(HttpStatusCode.BadRequest, "product_group_import.empty");
        }

        // No file part, and not a form.
        using (var client = platform.Administration.CreateClient())
        {
            using var none = new HttpRequestMessage(HttpMethod.Post, $"{Groups}/import");
            none.Headers.Authorization = new AuthenticationHeaderValue("Bearer", world.Person.Token);
            none.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
            none.Content = new MultipartFormDataContent { { new StringContent("x"), "other" } };
            using var noFile = await client.SendAsync(none, Ct);
            await noFile.ProblemAsync(HttpStatusCode.BadRequest, "product_group_import.missing");

            using var json = new HttpRequestMessage(HttpMethod.Post, $"{Groups}/import");
            json.Headers.Authorization = new AuthenticationHeaderValue("Bearer", world.Person.Token);
            json.Headers.Add(ErpHeaders.CompanyId, world.Company.ToString(CultureInfo.InvariantCulture));
            json.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
            using var notAForm = await client.SendAsync(json, Ct);
            notAForm.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        }

        (await NumbersAsync(world)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_list_of_several_hundred_groups_is_loaded_in_one_go_and_each_group_is_one_entry_in_the_activity_log()
    {
        var world = await SetUpAsync();
        var rows = new List<object?[]> { Head };
        for (var main = 1; main <= 8; main++)
        {
            var mainNumber = (main * 10).ToString(CultureInfo.InvariantCulture);
            rows.Add(Line(mainNumber, null, mainNumber, $"Main group {mainNumber}", "MG"));
            for (var sub = 1; sub <= 6; sub++)
            {
                var subNumber = $"{mainNumber}{sub * 10}";
                rows.Add(Line(mainNumber, subNumber, subNumber, $"Sub group {subNumber}", "SG"));
                for (var product = 1; product <= 5; product++)
                {
                    rows.Add(Line(mainNumber, subNumber, $"{subNumber}{product * 10}", $"Product group {subNumber}{product * 10}", "PG"));
                }
            }
        }

        JsonElement result = default;
        var seen = await ActivityWatch.DuringAsync(platform, async () => result = await ImportAsync(world, List([.. rows]), commit: true));

        Counts(result).ShouldBe((8 + 48 + 240, 296, 0, 0, 0, 0));
        (await GetAsync(world, $"{Groups}?pageSize=1")).GetProperty("totalCount").GetInt64().ShouldBe(296);
        (await NumbersAsync(world, "level=product")).Count.ShouldBe(200, "a page holds 200 rows at most");
        var logged = seen.Where(entry => entry.Entity == "ProductGroup").ToList();
        logged.Count.ShouldBe(296, "each group is logged like one that was typed");
        logged.ShouldAllBe(entry => entry.Type == "Create" && entry.Module == "Procurement" && entry.Section == "Basic" && entry.CompanyId == world.Company);
    }

    // ---- reading a file back ----------------------------------------------------------------------------------------------------------------

    private static async Task<SourceDocument> LoadAsync(string name, byte[] content)
    {
        var loaded = await new SourceDocumentLoader().LoadAsync(name, Xlsx, content, Ct);
        loaded.IsSuccess.ShouldBeTrue(loaded.IsFailure ? loaded.Error.Message : string.Empty);
        return loaded.Value;
    }

    private static async Task<SourceDocument> LoadPdfAsync(byte[] content)
    {
        var loaded = await new SourceDocumentLoader().LoadAsync("groups.pdf", Pdf, content, Ct);
        loaded.IsSuccess.ShouldBeTrue(loaded.IsFailure ? loaded.Error.Message : string.Empty);
        return loaded.Value;
    }

    /// <summary>The rows of the sheet under its headings, as the text of each cell.</summary>
    private static (List<string> Headings, List<List<string>> Rows) Table(SourceDocument document, string firstHeading)
    {
        var sheet = document.Sheets.ShouldHaveSingleItem();
        var header = sheet.Rows.ToList().FindIndex(row => row.Count > 0 && row[0].Text == firstHeading);
        header.ShouldBeGreaterThanOrEqualTo(0, $"a row of headings that starts with '{firstHeading}'");
        var headings = sheet.Rows[header].Select(cell => cell.Text).Where(text => !string.IsNullOrEmpty(text)).ToList();
        var rows = sheet.Rows.Skip(header + 1).Select(row => row.Take(headings.Count).Select(cell => cell.Text).ToList()).Where(row => row.Any(text => !string.IsNullOrEmpty(text))).ToList();
        return (headings, rows);
    }
}
