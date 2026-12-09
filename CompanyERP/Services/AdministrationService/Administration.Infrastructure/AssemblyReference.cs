using System.Reflection;

namespace CompanyERP.Administration.Infrastructure;

/// <summary>Anchor for assembly scanning (handler registration, architecture tests).</summary>
public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
}
