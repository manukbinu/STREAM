using CompanyERP.Persistence.Tests.Support;
using CompanyERP.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace CompanyERP.Persistence.Tests;

/// <summary>Stale edits are detected with PostgreSQL's row version (xmin) and reported as a conflict, never silently overwritten.</summary>
[Collection(PersistenceGroup.Name)]
public sealed class ConcurrencyTests(PersistenceFixture fixture) : IAsyncLifetime
{
    public ValueTask InitializeAsync() => new(fixture.ResetAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<long> CreateNoteAsync()
    {
        await using var scope = fixture.NewScope();
        var db = PersistenceFixture.Db(scope);
        var note = new Note { Title = "shared" };
        db.Notes.Add(note);
        await db.SaveChangesAsync(Ct);
        return note.Id;
    }

    [Fact]
    public async Task The_second_of_two_competing_edits_is_rejected_as_a_conflict()
    {
        var id = await CreateNoteAsync();

        await using var first = fixture.NewScope();
        await using var second = fixture.NewScope();
        var firstDb = PersistenceFixture.Db(first);
        var secondDb = PersistenceFixture.Db(second);

        var firstCopy = await firstDb.Notes.SingleAsync(n => n.Id == id, Ct);
        var secondCopy = await secondDb.Notes.SingleAsync(n => n.Id == id, Ct);

        firstCopy.Title = "first writer";
        await firstDb.SaveChangesAsync(Ct);

        secondCopy.Title = "second writer";
        var conflict = await Should.ThrowAsync<ConcurrencyConflictException>(() => secondDb.SaveChangesAsync(Ct));
        conflict.InnerException.ShouldBeOfType<DbUpdateConcurrencyException>();

        await using var reader = fixture.NewScope();
        (await PersistenceFixture.Db(reader).Notes.SingleAsync(n => n.Id == id, Ct)).Title.ShouldBe("first writer");
    }

    [Fact]
    public async Task Editing_a_record_somebody_else_just_deleted_is_a_conflict()
    {
        var id = await CreateNoteAsync();

        await using var editor = fixture.NewScope();
        await using var deleter = fixture.NewScope();
        var editorDb = PersistenceFixture.Db(editor);
        var deleterDb = PersistenceFixture.Db(deleter);

        var editing = await editorDb.Notes.SingleAsync(n => n.Id == id, Ct);
        deleterDb.Notes.Remove(await deleterDb.Notes.SingleAsync(n => n.Id == id, Ct));
        await deleterDb.SaveChangesAsync(Ct);

        editing.Title = "too late";

        await Should.ThrowAsync<ConcurrencyConflictException>(() => editorDb.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Independent_edits_of_different_records_do_not_conflict()
    {
        var a = await CreateNoteAsync();
        var b = await CreateNoteAsync();

        await using var first = fixture.NewScope();
        await using var second = fixture.NewScope();
        var firstCopy = await PersistenceFixture.Db(first).Notes.SingleAsync(n => n.Id == a, Ct);
        var secondCopy = await PersistenceFixture.Db(second).Notes.SingleAsync(n => n.Id == b, Ct);

        firstCopy.Title = "a2";
        secondCopy.Title = "b2";

        await PersistenceFixture.Db(first).SaveChangesAsync(Ct);
        await PersistenceFixture.Db(second).SaveChangesAsync(Ct);
    }
}
