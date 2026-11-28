using Azure;
using Azure.Data.Tables;

namespace IdempotencyTechnique4
{
    /*
     * Stock Level Entity is the stored form of a product stock in the stock levels table:
     *   PartitionKey is the Sku of the product
     *   RowKey is constant, so that (PartitionKey, RowKey) is unique per product
     *   LastAppliedLsn and LastChangedAt record where the consumer is at for this product,
     *   they are stored in the same entity as the stock, so they change in the same write
     */
    public class StockLevelEntity : ITableEntity
    {
        public const string StockRowKey = "Stock";

        public string PartitionKey { get; set; } = default!;
        public string RowKey { get; set; } = StockRowKey;
        /*
         * Required by ITableEntity, the last write time of the entity,
         * set by Table storage on every write (not when the change happened at the source)
         * https://learn.microsoft.com/en-us/rest/api/storageservices/understanding-the-table-service-data-model#timestamp-property
         */
        public DateTimeOffset? Timestamp { get; set; }
        public ETag ETag { get; set; }

        public int QuantityOnHand { get; set; }

        /*
         * The Lsn of the last change applied to this product, any change
         * with a lower or equal Lsn is considered stale
         */
        public long LastAppliedLsn { get; set; }

        public DateTimeOffset LastChangedAt { get; set; }

        public static StockLevelEntity FromFirstChange(StockLevelChangedEvent change)
        {
            StockLevelEntity stock = new() { PartitionKey = change.Sku };
            stock.Apply(change);
            return stock;
        }

        /*
         * The stock is replaced by the final state carried by the event, not adjusted by a delta
         */
        public void Apply(StockLevelChangedEvent change)
        {
            QuantityOnHand = change.QuantityOnHand;
            LastAppliedLsn = change.Lsn;
            LastChangedAt = change.ChangedAt;
        }
    }
}
