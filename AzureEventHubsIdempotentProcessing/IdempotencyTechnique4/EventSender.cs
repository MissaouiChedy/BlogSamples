using Azure.Messaging.EventHubs;
using Azure.Messaging.EventHubs.Producer;

namespace IdempotencyTechnique4
{
    /*
     * Event Sender simulates the inventory system publishing its changes, it is responsible for:
     *   Owning the stock of each product (the source of truth) and sending its resulting state after each change
     *   Resending already sent changes, simulating producer retries
     *   Sending two changes out of order, showing that a skipped stale change loses nothing
     */
    public class EventSender(EventHubProducerClient eventHubProducerClient, string[] skus) : IAsyncDisposable
    {
        private const int InitialQuantityOnHand = 100;

        /*
         * The stock of each product at the source. It restarts at InitialQuantityOnHand on every run:
         * the first change of a product in a run replaces whatever the consumer stored before, since
         * its Lsn is newer, the events carry the complete state, and the producer is the source of truth
         */
        private readonly Dictionary<string, int> _quantitiesOnHand = skus.ToDictionary(sku => sku, _ => InitialQuantityOnHand);

        /*
         * Changes sent during this run, kept to be resent as duplicates
         */
        private readonly List<StockLevelChangedEvent> _sentChanges = [];

        private long _lastLsn;

        /*
         * Change the stock of a random product and send its resulting state
         */
        public async Task SendRandomChangeAsync()
        {
            StockLevelChangedEvent change = CreateRandomChange(skus[Random.Shared.Next(skus.Length)]);

            await SendChangeAsync(change);
            _sentChanges.Add(change);

            Console.WriteLine($"SENDER: Sent {Describe(change)}");
        }

        /*
         * Resend a random already sent change with the same body, simulating a producer retry
         * after a lost acknowledgment: Event Hubs stores a second event with its own sequence
         * number, carrying the same Lsn. When it isn't the latest change of the product, writing
         * it blindly would roll the stock back, the Lsn check skips it instead
         */
        public async Task ResendRandomChangeAsync()
        {
            if (_sentChanges.Count == 0)
            {
                Console.WriteLine("SENDER: No change sent yet in this run, press 's' first");
                return;
            }

            StockLevelChangedEvent change = _sentChanges[Random.Shared.Next(_sentChanges.Count)];

            await SendChangeAsync(change);

            Console.WriteLine($"SENDER: Resent {Describe(change)}");
        }

        /*
         * Make two changes to the same product and send the newer one first, simulating a change
         * that reaches the event hub after a newer one (concurrent publishers, or a retry that lands late).
         * The consumer skips the older one as stale, and unlike with deltas nothing is lost: the newer
         * change carries the final state, which already includes the older change
         */
        public async Task SendOutOfOrderChangesAsync()
        {
            string sku = skus[Random.Shared.Next(skus.Length)];
            StockLevelChangedEvent older = CreateRandomChange(sku);
            StockLevelChangedEvent newer = CreateRandomChange(sku);

            await SendChangeAsync(newer);
            Console.WriteLine($"SENDER: Sent newer {Describe(newer)}");

            await SendChangeAsync(older);
            Console.WriteLine($"SENDER: Sent older {Describe(older)} out of order, it will be skipped without loss");
        }

        /*
         * Apply a random restock or sale to the source stock, and describe the resulting state
         */
        private StockLevelChangedEvent CreateRandomChange(string sku)
        {
            bool isRestock = Random.Shared.Next(3) == 0;
            int delta = isRestock ? Random.Shared.Next(10, 51) : -Random.Shared.Next(1, 6);

            /*
             * The stock can't go below zero at the source, a sale of more units than available
             * sells what is left
             */
            int quantityOnHand = Math.Max(0, _quantitiesOnHand[sku] + delta);
            _quantitiesOnHand[sku] = quantityOnHand;

            StockLevelChangedEvent change = new(
                sku,
                quantityOnHand,
                isRestock ? "Restock" : "Sale",
                NextLsn(),
                DateTimeOffset.UtcNow);

            return change;
        }

        /*
         * In production the Lsn comes from the source database (the CDC __$start_lsn of the change).
         * Here it is simulated with clock ticks, so that it keeps increasing across runs: the stock levels
         * table persists between runs, a counter restarting at 1 would make every new change look older
         * than the stored one. The Lsn must never go backwards, a clock moved back would break this simulation
         */
        private long NextLsn()
        {
            _lastLsn = Math.Max(_lastLsn + 1, DateTime.UtcNow.Ticks);
            return _lastLsn;
        }

        /*
         * The Sku is the partition key: the changes of a product land in the same
         * Event Hubs partition and are received in the order they were sent
         */
        private Task SendChangeAsync(StockLevelChangedEvent change)
        {
            EventData eventData = new(BinaryData.FromObjectAsJson(change));

            return eventHubProducerClient.SendAsync([eventData], new SendEventOptions { PartitionKey = change.Sku });
        }

        private static string Describe(StockLevelChangedEvent change)
        {
            return $"stock level of {change.Sku} (Reason: {change.Reason}, QuantityOnHand: {change.QuantityOnHand}, Lsn: {change.Lsn})";
        }

        public ValueTask DisposeAsync()
        {
            return eventHubProducerClient.DisposeAsync();
        }
    }
}
