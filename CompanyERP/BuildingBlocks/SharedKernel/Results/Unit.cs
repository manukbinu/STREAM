namespace CompanyERP.SharedKernel.Results;

/// <summary>Stands in for "no data" so commands that return nothing still fit <c>Result&lt;T&gt;</c>.</summary>
public readonly record struct Unit
{
    public static readonly Unit Value;
}
