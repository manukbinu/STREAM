using System.Linq.Expressions;
using System.Reflection;
using CompanyERP.Administration.Application.Branches;
using CompanyERP.Administration.Application.Companies;
using CompanyERP.Administration.Domain.Branches;
using CompanyERP.Administration.Domain.Companies;

namespace CompanyERP.Administration.Tests.Companies;

public sealed class CompanyMappingTests
{
    private static readonly DateTimeOffset Made = new(2026, 12, 9, 10, 15, 30, TimeSpan.Zero);

    private static Company FullCompany()
    {
        var company = Company.Create(new CompanyProfile(
            "ABC", "ABC Company", "ABC Trading LLC", "REG-1", "TAX-1", "info@abc.example", "+971 4", "https://abc.example",
            "Street 1", "Floor 2", "Dubai", "Dubai State", "00000", "AE", "Asia/Dubai"));
        company.MarkCreated(7, Made);
        company.MarkModified(8, Made.AddHours(1));
        return company;
    }

    [Fact]
    public void A_detail_carries_every_field_of_the_company_in_the_right_place()
    {
        var detail = CompanyMapping.DetailOf(FullCompany(), version: 4321, branchCount: 3);

        detail.Code.ShouldBe("ABC");
        detail.Name.ShouldBe("ABC Company");
        detail.LegalName.ShouldBe("ABC Trading LLC");
        detail.Email.ShouldBe("info@abc.example");
        detail.Phone.ShouldBe("+971 4");
        detail.CountryCode.ShouldBe("AE");
        detail.TimeZone.ShouldBe("Asia/Dubai");
        detail.IsActive.ShouldBeTrue();
        detail.IsDeleted.ShouldBeFalse();
        detail.Version.ShouldBe(4321u);
        detail.RegistrationNumber.ShouldBe("REG-1");
        detail.TaxNumber.ShouldBe("TAX-1");
        detail.Website.ShouldBe("https://abc.example");
        detail.AddressLine1.ShouldBe("Street 1");
        detail.AddressLine2.ShouldBe("Floor 2");
        detail.City.ShouldBe("Dubai");
        detail.State.ShouldBe("Dubai State");
        detail.PostalCode.ShouldBe("00000");
        detail.BranchCount.ShouldBe(3);
        detail.CreatedAt.ShouldBe(Made);
        detail.ModifiedAt.ShouldBe(Made.AddHours(1));
    }

    [Fact]
    public void A_company_nobody_has_changed_has_no_modified_time()
    {
        var company = Company.Create(new CompanyProfile("ABC", "ABC Company"));
        company.MarkCreated(7, Made);

        CompanyMapping.DetailOf(company, 1, 0).ModifiedAt.ShouldBeNull();
    }

    [Fact]
    public void A_deleted_company_says_so()
    {
        var company = FullCompany();
        company.MarkDeleted(9, Made);

        CompanyMapping.DetailOf(company, 1, 0).IsDeleted.ShouldBeTrue();
    }

    [Fact]
    public void The_input_of_a_form_becomes_the_profile_the_entity_takes_field_for_field()
    {
        var input = new CompanyInput
        {
            Code = "C",
            Name = "N",
            LegalName = "L",
            RegistrationNumber = "R",
            TaxNumber = "T",
            Email = "E",
            Phone = "P",
            Website = "W",
            AddressLine1 = "A1",
            AddressLine2 = "A2",
            City = "Ci",
            State = "St",
            PostalCode = "Po",
            CountryCode = "Co",
            TimeZone = "Tz",
        };

        var profile = input.ToProfile();

        profile.ShouldBe(new CompanyProfile("C", "N", "L", "R", "T", "E", "P", "W", "A1", "A2", "Ci", "St", "Po", "Co", "Tz"));
        new CompanyInput().ToProfile().Code.ShouldBe(string.Empty, "a form that sent nothing is judged, not crashed on");
    }

    [Fact]
    public void A_row_of_a_list_reads_each_column_from_the_property_of_the_same_name()
    {
        AssertEachArgumentIsThePropertyItIsNamedAfter<Company, CompanySummary>(CompanyMapping.SummaryOf);
    }

    [Fact]
    public void A_row_of_a_branch_list_reads_each_column_from_the_property_of_the_same_name()
    {
        AssertEachArgumentIsThePropertyItIsNamedAfter<Branch, BranchSummary>(BranchMapping.SummaryOf);
    }

    [Fact]
    public void A_branch_detail_carries_every_field_of_the_branch_in_the_right_place()
    {
        var branch = Branch.Create(new BranchProfile("DXB", "Dubai Branch", "dxb@abc.example", "+971 4", "Street 1", "Floor 2", "Dubai", "Dubai State", "00000", "AE"));
        branch.MarkCreated(7, Made);

        var detail = BranchMapping.DetailOf(branch, 99);

        detail.Code.ShouldBe("DXB");
        detail.Name.ShouldBe("Dubai Branch");
        detail.Email.ShouldBe("dxb@abc.example");
        detail.Phone.ShouldBe("+971 4");
        detail.AddressLine1.ShouldBe("Street 1");
        detail.AddressLine2.ShouldBe("Floor 2");
        detail.City.ShouldBe("Dubai");
        detail.State.ShouldBe("Dubai State");
        detail.PostalCode.ShouldBe("00000");
        detail.CountryCode.ShouldBe("AE");
        detail.IsActive.ShouldBeTrue();
        detail.IsDeleted.ShouldBeFalse();
        detail.Version.ShouldBe(99u);
        detail.CreatedAt.ShouldBe(Made);
        detail.ModifiedAt.ShouldBeNull();
    }

    [Fact]
    public void The_input_of_a_branch_form_becomes_the_profile_the_entity_takes_field_for_field()
    {
        var input = new BranchInput { Code = "C", Name = "N", Email = "E", Phone = "P", AddressLine1 = "A1", AddressLine2 = "A2", City = "Ci", State = "St", PostalCode = "Po", CountryCode = "Co" };

        input.ToProfile().ShouldBe(new BranchProfile("C", "N", "E", "P", "A1", "A2", "Ci", "St", "Po", "Co"));
    }

    /// <summary>
    /// A row of a list is built in the query, by position: nine strings in a row cannot be told apart by the compiler, so a column that slipped into the wrong
    /// place would be a wrong value on a screen. Each argument of the constructor must be the entity's property named like the parameter (or, for the version,
    /// the row version read by name).
    /// </summary>
    private static void AssertEachArgumentIsThePropertyItIsNamedAfter<TEntity, TRow>(Expression<Func<TEntity, TRow>> projection)
    {
        var construction = projection.Body.ShouldBeAssignableTo<NewExpression>()!;
        var parameters = construction.Constructor!.GetParameters();

        construction.Arguments.Count.ShouldBe(parameters.Length);

        for (var index = 0; index < parameters.Length; index++)
        {
            var parameter = parameters[index].Name!;
            var argument = construction.Arguments[index];

            if (parameter == "Version")
            {
                var call = argument.ShouldBeAssignableTo<MethodCallExpression>()!;
                call.Method.Name.ShouldBe("Property");
                call.Arguments[1].ShouldBeAssignableTo<ConstantExpression>()!.Value.ShouldBe("xmin");
                continue;
            }

            var member = argument.ShouldBeAssignableTo<MemberExpression>()!;
            member.Member.ShouldBeAssignableTo<PropertyInfo>();
            member.Member.Name.ShouldBe(parameter, $"column {index + 1} of the row");
        }
    }
}
