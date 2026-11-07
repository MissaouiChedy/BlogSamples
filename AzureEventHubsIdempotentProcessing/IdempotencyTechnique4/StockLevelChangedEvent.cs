namespace IdempotencyTechnique4
{
    /*
     * A declarative change of a single product stock, emitted by the inventory system:
     *   QuantityOnHand is the resulting stock after the change (final state), not a delta:
     *   an event skipped as older than the stored state loses nothing, the newer one already contains it
     *   Reason describes what caused the change (a restock or a sale), for information only
     *   Lsn is the ordering metadata supplied by the producer, it stands in for the
     *   SQL Server CDC log sequence number (__$start_lsn) of the change
     *   https://learn.microsoft.com/en-us/sql/relational-databases/system-tables/cdc-capture-instance-ct-transact-sql
     *   ChangedAt is when the change happened at the source, for information only
     *
     * The event is about one entity (the Sku), so that it carries the complete state of that
     * entity, and one ordering value per entity is enough
     */
    public record StockLevelChangedEvent(
        string Sku, int QuantityOnHand, string Reason, long Lsn, DateTimeOffset ChangedAt);
}
