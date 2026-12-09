using CompanyERP.Common.Infrastructure.Persistence;
using CompanyERP.Persistence.Tests.Support;
using CompanyERP.SharedKernel.Identity;
using CompanyERP.SharedKernel.Organization;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Persistence.Tests;

/// <summary>The eight audit columns, soft delete and restore, and ids, on real PostgreSQL.</summary>
[Collection(PersistenceGroup.Name)]
public sealed class AuditStampingTests(PersistenceFixture fixture) : IAsyncLifetime
{
    public ValueTask InitializeAsync() => new(fixture.ResetAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<Note> CreateNoteAsync(string title = "first")
    {
        await using var scope = fixture.NewScope();
        var db = PersistenceFixture.Db(scope);
        var note = new Note { Title = title };
        db.Notes.Add(note);
        await db.SaveChangesAsync(Ct);
        return note;
    }

    private async Task<Note?> ReadNoteAsync(long id, bool includeDeleted = false)
    {
        await using var scope = fixture.NewScope();
        var query = PersistenceFixture.Db(scope).Notes.AsNoTracking();
        return await (includeDeleted ? query.IncludeDeleted() : query).SingleOrDefaultAsync(note => note.Id == id, Ct);
    }

    [Fact]
    public async Task A_new_row_is_stamped_with_the_signed_in_user_and_the_current_utc_time()
    {
        fixture.User.SignIn(42, "ada");

        var note = await CreateNoteAsync();

        var stored = await ReadNoteAsync(note.Id);
        stored.ShouldNotBeNull();
        stored.CreatedBy.ShouldBe(42);
        stored.CreatedAt.ShouldBe(PersistenceFixture.Start);
        stored.CreatedAt.Offset.ShouldBe(TimeSpan.Zero);
        stored.ModifiedBy.ShouldBeNull();
        stored.ModifiedAt.ShouldBeNull();
        stored.IsDeleted.ShouldBeFalse();
    }

    [Fact]
    public async Task A_row_nobody_owns_is_stamped_with_the_system_identity_never_left_empty()
    {
        var note = await CreateNoteAsync();

        (await ReadNoteAsync(note.Id))!.CreatedBy.ShouldBe(SystemIdentity.SystemUserId);
    }

    [Fact]
    public async Task An_update_records_who_and_when_and_leaves_the_creation_facts_alone()
    {
        fixture.User.SignIn(42, "ada");
        var note = await CreateNoteAsync();

        fixture.Time.Advance(TimeSpan.FromHours(3));
        fixture.User.SignIn(77, "grace");

        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            var tracked = await db.Notes.SingleAsync(n => n.Id == note.Id, Ct);
            tracked.Title = "renamed";
            await db.SaveChangesAsync(Ct);
        }

        var stored = await ReadNoteAsync(note.Id);
        stored!.Title.ShouldBe("renamed");
        stored.CreatedBy.ShouldBe(42);
        stored.CreatedAt.ShouldBe(PersistenceFixture.Start);
        stored.ModifiedBy.ShouldBe(77);
        stored.ModifiedAt.ShouldBe(PersistenceFixture.Start.AddHours(3));
    }

    [Fact]
    public async Task Removing_a_row_keeps_it_flagged_deleted_and_hides_it_from_normal_queries()
    {
        fixture.User.SignIn(42, "ada");
        var note = await CreateNoteAsync();

        fixture.Time.Advance(TimeSpan.FromMinutes(5));
        fixture.User.SignIn(99, "root");

        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            db.Notes.Remove(await db.Notes.SingleAsync(n => n.Id == note.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        (await ReadNoteAsync(note.Id)).ShouldBeNull("normal queries must not see a deleted row");

        var stored = await ReadNoteAsync(note.Id, includeDeleted: true);
        stored.ShouldNotBeNull("the row is still there");
        stored.IsDeleted.ShouldBeTrue();
        stored.DeletedBy.ShouldBe(99);
        stored.DeletedAt.ShouldBe(PersistenceFixture.Start.AddMinutes(5));
    }

    [Fact]
    public async Task Only_deleted_rows_can_be_listed_for_a_recycle_bin()
    {
        var kept = await CreateNoteAsync("kept");
        var gone = await CreateNoteAsync("gone");

        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            db.Notes.Remove(await db.Notes.SingleAsync(n => n.Id == gone.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        await using var reader = fixture.NewScope();
        var deleted = await PersistenceFixture.Db(reader).Notes.OnlyDeleted().Select(n => n.Id).ToListAsync(Ct);

        deleted.ShouldBe([gone.Id]);
        deleted.ShouldNotContain(kept.Id);
    }

    [Fact]
    public async Task A_deleted_row_can_be_restored_and_the_restore_is_stamped()
    {
        fixture.User.SignIn(42, "ada");
        var note = await CreateNoteAsync();

        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            db.Notes.Remove(await db.Notes.SingleAsync(n => n.Id == note.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        fixture.Time.Advance(TimeSpan.FromDays(1));
        fixture.User.SignIn(77, "grace");

        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            var deleted = await db.Notes.IncludeDeleted().SingleAsync(n => n.Id == note.Id, Ct);
            deleted.Restore().IsSuccess.ShouldBeTrue();
            await db.SaveChangesAsync(Ct);
        }

        var stored = await ReadNoteAsync(note.Id);
        stored.ShouldNotBeNull("a restored row is visible again");
        stored.IsDeleted.ShouldBeFalse();
        stored.DeletedBy.ShouldBeNull();
        stored.DeletedAt.ShouldBeNull();
        stored.ModifiedBy.ShouldBe(77);
        stored.ModifiedAt.ShouldBe(PersistenceFixture.Start.AddDays(1));
    }

    [Fact]
    public async Task A_business_rule_can_forbid_restoring_a_record()
    {
        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            db.PinnedNotes.Add(new PinnedNote { Title = "pinned" });
            await db.SaveChangesAsync(Ct);
        }

        await using (var scope = fixture.NewScope())
        {
            var db = PersistenceFixture.Db(scope);
            db.PinnedNotes.Remove(await db.PinnedNotes.SingleAsync(Ct));
            await db.SaveChangesAsync(Ct);
        }

        await using var restoring = fixture.NewScope();
        var context = PersistenceFixture.Db(restoring);
        var deleted = await context.PinnedNotes.IncludeDeleted().SingleAsync(Ct);

        var result = deleted.Restore();

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("note.pinned");
        deleted.IsDeleted.ShouldBeTrue("a refused restore changes nothing");
    }

    [Fact]
    public async Task Ids_come_from_one_sequence_per_schema_starting_at_1000_and_are_unique_across_tables()
    {
        var first = await CreateNoteAsync("a");
        var second = await CreateNoteAsync("b");

        await using var scope = fixture.NewScope(org => org.SetSystem(SystemScopeReasons.Migrator));
        var db = PersistenceFixture.Db(scope);
        var customer = new Customer { Name = "c", CompanyId = 1 };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(Ct);

        first.Id.ShouldBeGreaterThanOrEqualTo(SystemIdentity.FirstGeneratedId);
        new[] { first.Id, second.Id, customer.Id }.Distinct().Count().ShouldBe(3, "ids are unique across entity types in a schema");
    }
}
