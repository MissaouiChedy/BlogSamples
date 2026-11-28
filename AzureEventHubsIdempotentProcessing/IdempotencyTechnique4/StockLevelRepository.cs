using Azure;
using Azure.Data.Tables;
using Azure.Data.Tables.Models;

namespace IdempotencyTechnique4
{
    /*
     * Stock Level Repository holds the natural state of the consumer: the stock of each product, in Azure Table storage.
     * Each change event carries the resulting stock, and each product remembers the Lsn of the last change applied to it:
     *   A change with an Lsn lower or equal to the stored one is a duplicate or a stale event and is skipped,
     *   skipping it loses nothing, since the stored state is newer and complete
     *   The stock and the Lsn are written in the same operation, there is no failure window in between
     *   The write is conditional on the ETag read, so a concurrent writer can't roll the stock back to an older state
     */
    public class StockLevelRepository(TableClient tableClient)
    {
        /*
         * The retry only matters with two consumers writing the same product concurrently, during a
         * partition ownership change (a consumer that lost the partition still processing an old event).
         * The sample runs a single consumer and doesn't demonstrate this case: the changes of a product
         * land in the same Event Hubs partition, whose events are handled sequentially, so it never retries.
         * A failed conditional write means another writer won, the next attempt re-reads the product and
         * re-checks the Lsn (skip if stale, apply on the fresh entity otherwise).
         * The bound prevents an endless loop on a product that keeps changing
         */
        private const int MaxAttempts = 5;

        public async Task<StockLevelResult> TryApplyChangeAsync(StockLevelChangedEvent change)
        {
            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                NullableResponse<StockLevelEntity> response = await tableClient
                    .GetEntityIfExistsAsync<StockLevelEntity>(change.Sku, StockLevelEntity.StockRowKey);

                StockLevelEntity? stock = response.HasValue ? response.Value : null;

                /*
                 * This is the staleness check: the stored Lsn tells where the consumer is at for this product
                 */
                if (stock is not null && change.Lsn <= stock.LastAppliedLsn)
                {
                    return new StockLevelResult(false, stock.QuantityOnHand, stock.LastAppliedLsn);
                }

                try
                {
                    if (stock is null)
                    {
                        stock = StockLevelEntity.FromFirstChange(change);

                        /*
                         * Fails with 409 Conflict when another writer created the product in between
                         */
                        await tableClient.AddEntityAsync(stock);
                    }
                    else
                    {
                        stock.Apply(change);

                        /*
                         * Fails with 412 Precondition Failed when another writer updated the product
                         * since it was read: the check above and this write behave as one atomic step.
                         * This is the fencing: a consumer that lost the partition ownership and still
                         * processes an old event can't overwrite the newer state written by the new owner
                         */
                        await tableClient.UpdateEntityAsync(stock, stock.ETag, TableUpdateMode.Replace);
                    }

                    return new StockLevelResult(true, stock.QuantityOnHand, stock.LastAppliedLsn);
                }
                catch (RequestFailedException ex) when (IsConcurrentWrite(ex))
                {
                    /*
                     * Another writer won the race, which only happens with several consumers writing the same
                     * product during a partition ownership change (not demonstrated by the sample): read the
                     * product again and re-evaluate the Lsn
                     */
                    Console.WriteLine($"RECEIVER: ==> Concurrent write on {change.Sku}, retrying (attempt {attempt})");
                }
            }

            throw new InvalidOperationException($"Could not apply change {change.Lsn} on {change.Sku} after {MaxAttempts} attempts");
        }

        private static bool IsConcurrentWrite(RequestFailedException ex)
        {
            return (ex.Status == 409 && ex.ErrorCode == TableErrorCode.EntityAlreadyExists)
                || (ex.Status == 412 && ex.ErrorCode == TableErrorCode.UpdateConditionNotSatisfied);
        }
    }

    public record StockLevelResult(bool Applied, int QuantityOnHand, long LastAppliedLsn);
}
