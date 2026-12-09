namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// Every test that uses the whole backend shares one running copy of it and runs one after another. They share the databases, and some of
/// them drive the outbox by hand, switch a service "off" or count events: none of which tolerates a neighbour doing the same at the same time.
/// (The tests of the authentication life cycle run beside them: they use their own copy of Identity and a clock they move.)
/// </summary>
[CollectionDefinition(Name)]
public sealed class SharedPlatform : ICollectionFixture<PlatformFixture>
{
    public const string Name = "Platform";
}
