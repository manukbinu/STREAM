using System.Collections.Concurrent;
using CompanyERP.Common.Web.Security;
using CompanyERP.Contracts.Security;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyERP.Services.IntegrationTests.Support;

/// <summary>
/// The people who exist only in the tests of the Administration service, with exactly the permissions and the scope (companies, branches) a test gives them.
/// Their access tokens are real (signed with Identity's key, valid in every way); what the service is told about them, when it asks for their security
/// snapshot, comes from here instead of from Identity. So a test can sign in as "a person who may edit companies and works in two branches of one company"
/// without Identity having to know how to say so, and without the test depending on how Identity works out a scope. Anybody who is not in the directory is
/// answered by the real Identity, so everything else the platform does is untouched.
/// </summary>
public sealed class AdministrationPeople
{
    private readonly ConcurrentDictionary<long, SecuritySnapshot> _snapshots = new();
    private readonly Lock _gate = new();
    private Task<string>? _keyId;

    /// <summary>
    /// The id of the key Identity signs with: a token made for a person of the tests claims to be signed by it. Found by letting a real person sign in once;
    /// it is the same for the life of the platform.
    /// </summary>
    internal Task<string> KeyIdAsync(PlatformFixture platform)
    {
        lock (_gate)
        {
            return _keyId ??= FindKeyIdAsync(platform);
        }
    }

    private static async Task<string> FindKeyIdAsync(PlatformFixture platform) => TokenForge.KeyIdOf((await Visitor.SignInAsync(platform)).AccessToken);

    public void Publish(SecuritySnapshot snapshot) => _snapshots[snapshot.UserId] = snapshot;

    internal bool TryGet(long userId, out SecuritySnapshot? snapshot) => _snapshots.TryGetValue(userId, out snapshot);

    /// <summary>Puts the directory in front of the service's own source of snapshots, for the people in it.</summary>
    public void Install(IServiceCollection services)
    {
        var original = services.Last(descriptor => descriptor.ServiceType == typeof(ISecuritySnapshotSource));
        services.Remove(original);

        services.AddSingleton<ISecuritySnapshotSource>(provider =>
            new DirectorySnapshotSource(this, (ISecuritySnapshotSource)original.ImplementationFactory!(provider)));
    }

    private sealed class DirectorySnapshotSource(AdministrationPeople directory, ISecuritySnapshotSource real) : ISecuritySnapshotSource
    {
        public ValueTask<SecuritySnapshot?> GetAsync(long userId, CancellationToken cancellationToken) =>
            directory.TryGet(userId, out var snapshot) ? ValueTask.FromResult(snapshot) : real.GetAsync(userId, cancellationToken);
    }
}
