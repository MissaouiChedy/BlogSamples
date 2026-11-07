using StackExchange.Redis;

namespace IdempotencyTechnique1
{
    /*
     * Processed Events Store remembers the MessageId of processed events in Redis:
     *   Keys are scoped by consumer group, since each consumer group is an independent reader
     *   Keys expire after a TTL, which is refreshed each time a duplicate is skipped
     */
    public class ProcessedEventsStore
    {
        public string EventhubNamespace { get; private set; }
        public string Eventhub { get; private set; }
        public string ConsumerGroup { get; private set; }

        private readonly IDatabase _cache;

        private readonly TimeSpan _processedEventTtl;

        public ProcessedEventsStore(
            ConnectionMultiplexer redisConnection,
            string eventHubNamespace,
            string eventhub,
            string consumerGroup,
            TimeSpan processedEventTtl)
        {
            _cache = redisConnection.GetDatabase();

            EventhubNamespace = eventHubNamespace;
            Eventhub = eventhub;
            ConsumerGroup = consumerGroup;
            _processedEventTtl = processedEventTtl;
        }

        /*
         * Returns true when the MessageId was already recorded, and restarts its TTL in the same command:
         * EXPIRE only succeeds on an existing key, so the check and the refresh are one atomic step.
         * The refresh keeps the key alive as long as duplicates keep arriving: a duplicate resent by the
         * producer is retained by the event hub from its own enqueue time, and can be replayed after the
         * TTL started by the original event has run out
         */
        public async Task<bool> IsProcessedAsync(string messageId)
        {
            return await _cache.KeyExpireAsync(GetProcessedEventKey(messageId), _processedEventTtl);
        }

        /*
         * SET NX only writes the key when it doesn't exist yet, so the first record is kept.
         * It doesn't prevent concurrent duplicates: two consumers can both pass IsProcessedAsync
         * and send the email before either one records the MessageId. Returns false when
         * the MessageId was already recorded
         */
        public async Task<bool> MarkAsProcessedAsync(string messageId)
        {
            return await _cache.StringSetAsync(
                GetProcessedEventKey(messageId),
                DateTime.UtcNow.ToString("o"),
                _processedEventTtl,
                When.NotExists);
        }

        private string GetProcessedEventKey(string messageId)
        {
            return $"{EventhubNamespace}|{Eventhub}|{ConsumerGroup}|processed|{messageId}";
        }
    }
}
