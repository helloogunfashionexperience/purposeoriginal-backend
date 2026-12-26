namespace PurposeOriginal.Api.Domain.Common;

/// <summary>
/// Id plus timestamps. AppDbContext fills CreatedAt and UpdatedAt on save.
/// </summary>
/// <remarks>
/// The Id is set in code, so EF can't tell a new entity from an existing one by its key. Add new entities with
/// <c>db.Set.Add(...)</c>. If a new child is only put in the collection of a parent that is already tracked,
/// EF treats it as existing and tries an UPDATE (0 rows → DbUpdateConcurrencyException).
/// Adding a new parent together with its children is fine: <c>Add</c> marks the whole graph as new.
/// </remarks>
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
