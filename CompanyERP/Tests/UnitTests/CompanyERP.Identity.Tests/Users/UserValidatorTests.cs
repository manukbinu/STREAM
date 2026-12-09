using CompanyERP.Identity.Application.Authentication;
using CompanyERP.Identity.Application.Shared;
using CompanyERP.Identity.Application.Users;
using CompanyERP.SharedKernel.Paging;
using FluentValidation;

namespace CompanyERP.Identity.Tests.Users;

/// <summary>Every field rule of the people endpoints, with the words a person sees beside the field.</summary>
public sealed class UserValidatorTests
{
    private static readonly AuthSettings Settings = new();

    private static readonly CreateUserCommandValidator Create = new(Settings);
    private static readonly UpdateUserCommandValidator Update = new();
    private static readonly ResetUserPasswordCommandValidator Reset = new(Settings);
    private static readonly SaveUserAccessCommandValidator Save = new();

    private const string GoodPassword = "a-long-enough-password";

    private static CreateUserCommand NewUser(string? username = "ada", string? displayName = "Ada Lovelace", string? email = "ada@example.test", string? password = GoodPassword) =>
        new(username!, displayName!, email, password!);

    private static Dictionary<string, string[]> Problems<T>(IValidator<T> validator, T instance) =>
        validator.Validate(instance).Errors
            .GroupBy(error => char.ToLowerInvariant(error.PropertyName[0]) + error.PropertyName[1..])
            .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());

    // --- creating ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_good_person_has_no_problems_and_the_email_may_be_left_out()
    {
        Problems(Create, NewUser()).ShouldBeEmpty();
        Problems(Create, NewUser(email: null)).ShouldBeEmpty();
        Problems(Create, NewUser(email: "   ")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("", "Enter a username.")]
    [InlineData("   ", "Enter a username.")]
    [InlineData(null, "Enter a username.")]
    [InlineData("two\nlines", "The username cannot contain control characters.")]
    public void A_username_must_be_there_and_plain(string? username, string expected)
    {
        Problems(Create, NewUser(username: username))["username"].ShouldBe([expected]);
    }

    [Fact]
    public void A_username_has_at_most_a_hundred_characters_not_counting_the_spaces_around_it()
    {
        Problems(Create, NewUser(username: new string('a', 101)))["username"].ShouldBe(["Use at most 100 characters."]);
        Problems(Create, NewUser(username: new string('a', 100))).ShouldBeEmpty();
        Problems(Create, NewUser(username: "  " + new string('a', 100) + "  ")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("", "Enter a name.")]
    [InlineData(" ", "Enter a name.")]
    [InlineData(null, "Enter a name.")]
    public void A_display_name_must_be_there(string? name, string expected)
    {
        Problems(Create, NewUser(displayName: name))["displayName"].ShouldBe([expected]);
        Problems(Update, new UpdateUserCommand(1, name!, null, 1))["displayName"].ShouldBe([expected]);
    }

    [Fact]
    public void A_display_name_has_at_most_two_hundred_characters()
    {
        Problems(Create, NewUser(displayName: new string('n', 201)))["displayName"].ShouldBe(["Use at most 200 characters."]);
        Problems(Create, NewUser(displayName: new string('n', 200))).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("a@b.co")]
    [InlineData("first.last+tag@sub.example.org")]
    [InlineData("UPPER@EXAMPLE.TEST")]
    [InlineData("o'brien@example.test")]
    [InlineData("  padded@example.test  ")]
    public void Ordinary_addresses_are_good(string email)
    {
        Problems(Create, NewUser(email: email)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not-an-address")]
    [InlineData("two@@example.test")]
    [InlineData("white space@example.test")]
    [InlineData("Ada <ada@example.test>")]
    [InlineData("ada@example.test, bob@example.test")]
    [InlineData("@example.test")]
    [InlineData("ada@")]
    public void An_email_that_is_given_must_look_like_an_address(string email)
    {
        Problems(Create, NewUser(email: email))["email"].ShouldBe(["Enter a valid email address."]);
        Problems(Update, new UpdateUserCommand(1, "Ada", email, 1))["email"].ShouldBe(["Enter a valid email address."]);
    }

    [Fact]
    public void An_email_has_at_most_254_characters()
    {
        var longest = new string('a', 242) + "@example.test"; // 255 characters
        longest.Length.ShouldBe(255);

        Problems(Create, NewUser(email: longest))["email"].ShouldBe(["Use at most 254 characters."]);
        Problems(Create, NewUser(email: longest[1..])).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("", "Enter a password.")]
    [InlineData("   ", "Enter a password.")]
    [InlineData("short", "Use at least 10 characters.")]
    public void The_password_must_meet_the_policy_in_its_own_words_on_the_password_field(string password, string expected)
    {
        Problems(Create, NewUser(password: password))["password"].ShouldContain(expected);
    }

    [Fact]
    public void A_password_cannot_be_the_username_or_longer_than_128_characters()
    {
        Problems(Create, NewUser(username: "a-long-username", password: "a-long-username"))["password"].ShouldBe(["The password must not be the same as the username."]);
        Problems(Create, NewUser(password: new string('x', 129)))["password"].ShouldBe(["Use at most 128 characters."]);
        Problems(Create, NewUser(password: new string('x', 128))).ShouldBeEmpty();
    }

    [Fact]
    public void Every_problem_is_reported_at_once()
    {
        var problems = Problems(Create, NewUser(username: "", displayName: "", email: "x", password: "short"));

        problems.Keys.Order().ShouldBe(["displayName", "email", "password", "username"]);
    }

    [Fact]
    public void The_password_is_never_written_when_the_request_is_turned_into_text()
    {
        var text = NewUser(password: "hunter2-hunter2").ToString();

        text.ShouldContain("ada");
        text.ShouldNotContain("hunter2");
        new ResetUserPasswordCommand(7, "hunter2-hunter2").ToString().ShouldNotContain("hunter2");
    }

    // --- editing ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void An_edit_needs_the_version_it_was_read_at()
    {
        Problems(Update, new UpdateUserCommand(1, "Ada", null, null))["version"].ShouldBe(["Send the version the record was read at."]);
        Problems(Update, new UpdateUserCommand(1, "Ada", null, 12)).ShouldBeEmpty();
    }

    // --- resetting ----------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("", "Enter a password.")]
    [InlineData("short", "Use at least 10 characters.")]
    public void A_reset_needs_a_password_that_meets_the_policy_on_the_new_password_field(string password, string expected)
    {
        Problems(Reset, new ResetUserPasswordCommand(1, password))["newPassword"].ShouldContain(expected);
        Problems(Reset, new ResetUserPasswordCommand(1, GoodPassword)).ShouldBeEmpty();
    }

    // --- the access page ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Saving_the_access_page_needs_a_version_the_roles_and_the_companies()
    {
        var problems = Problems(Save, new SaveUserAccessCommand(1, null, null, null, null, null));

        problems.Keys.Order().ShouldBe(["companies", "roleIds", "version"]);
        problems["version"].ShouldBe(["Send the version the page was read at."]);
        problems["roleIds"].ShouldBe(["Send the roles the person has, empty if they have none."]);
        problems["companies"].ShouldBe(["Send the companies the person has, empty if they have none."]);
    }

    [Fact]
    public void An_empty_page_is_a_page_and_a_company_entry_must_be_there()
    {
        Problems(Save, new SaveUserAccessCommand(1, 5, [], [], null, null)).ShouldBeEmpty();
        Problems(Save, new SaveUserAccessCommand(1, 5, [], [null!], null, null)).Keys.ShouldBe(["companies[0]"]);
    }

    [Fact]
    public void The_lists_are_not_endless()
    {
        var many = Enumerable.Range(1, 1001).Select(id => (long)id).ToList();

        Problems(Save, new SaveUserAccessCommand(1, 5, many, [], null, null)).Keys.ShouldBe(["roleIds"]);
        Problems(Save, new SaveUserAccessCommand(1, 5, [], [.. many.Select(id => new AccessCompanyRequest(id, true, null))], null, null)).Keys.ShouldBe(["companies"]);
    }

    // --- lists ------------------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("all", true)]
    [InlineData("ACTIVE", true)]
    [InlineData(" inactive ", true)]
    [InlineData("deleted", true)]
    [InlineData("everything", false)]
    [InlineData("1", false)]
    public void The_status_of_a_list_is_one_of_four_words_in_any_case_and_anything_else_is_refused(string? status, bool valid)
    {
        var query = new ListUsersQuery(new PageRequest(), status);

        new ListUsersQueryValidator().Validate(query).IsValid.ShouldBe(valid);
        ListStatuses.TryParse(status, out _).ShouldBe(valid);
    }

    [Theory]
    [InlineData("active", ListStatus.Active)]
    [InlineData("Inactive", ListStatus.Inactive)]
    [InlineData("DELETED", ListStatus.Deleted)]
    [InlineData("all", ListStatus.All)]
    [InlineData(null, ListStatus.All)]
    [InlineData("nonsense", ListStatus.All)]
    public void The_status_word_becomes_the_filter(string? word, ListStatus expected)
    {
        ListStatuses.Of(word).ShouldBe(expected);
    }
}
