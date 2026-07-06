namespace InventoMIS.Core.Common;

/// <summary>Base for all persisted entities.</summary>
public abstract class Entity
{
    public int Id { get; set; }
}

/// <summary>
/// Base for entities that carry an audit trail. Legacy only stored EnteredBy/EnteredDate on a
/// few tables (legacy-analysis L-10); the rewrite audits everything.
/// </summary>
public abstract class AuditableEntity : Entity
{
    public DateTime CreatedAtUtc { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime? ModifiedAtUtc { get; set; }
    public int? ModifiedByUserId { get; set; }
}

/// <summary>Thrown when a domain invariant is violated (e.g. unbalanced voucher).</summary>
public class DomainRuleException : Exception
{
    public DomainRuleException(string message) : base(message)
    {
    }
}
