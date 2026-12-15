using CompanyERP.Administration.Domain.Operations;

namespace CompanyERP.Administration.Tests.Operations;

public sealed class OperationsSettingsTests
{
    [Fact]
    public void The_vendors_an_import_leaves_out_are_kept_sorted_each_once()
    {
        var settings = OperationsSettings.Create();
        settings.VendorsLeftOut.ShouldBeNull();

        settings.LeaveVendorsOut(["91010452", "91000020", "91010452"]);
        settings.VendorsLeftOut.ShouldBe("91000020,91010452");

        settings.LeaveVendorsOut([]);
        settings.VendorsLeftOut.ShouldBeNull("nothing left out is nothing kept");
    }

    [Fact]
    public void A_list_too_long_to_keep_is_not_kept_at_all_rather_than_cut_in_the_middle_of_a_number()
    {
        var settings = OperationsSettings.Create();
        settings.LeaveVendorsOut(Enumerable.Range(10_000_000, 600).Select(number => number.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        settings.VendorsLeftOut.ShouldBeNull();
    }
}
