using Azure.Messaging.EventHubs;
using Azure.Messaging.EventHubs.Processor;
using System.Collections.Concurrent;

namespace IdempotencyTechnique4
{
    /*
     * Event Consumer is responsible for:
     *   Starting and Stopping Events consumption
     *   Replacing the product stock, the natural state of the consumer, with the final state carried by each event
     *   Skipping changes whose Lsn is not newer than the last one applied to the product
     */
    public class EventConsumer
    {
        private readonly EventProcessorClient _eventProcessorClient;
        private readonly StockLevelRepository _stockLevelRepository;

        /*
         * Checkpoint every _checkpointThreshold events per partition: events processed
         * since the last checkpoint are replayed after a restart
         */
        private readonly int _checkpointThreshold;
        private readonly ConcurrentDictionary<string, int> _checkpointCounters = new();

        public EventConsumer(
            EventProcessorClient eventProcessorClient,
            StockLevelRepository stockLevelRepository,
            int checkpointThreshold)
        {
            _eventProcessorClient = eventProcessorClient;
            _stockLevelRepository = stockLevelRepository;
            _checkpointThreshold = checkpointThreshold;

            _eventProcessorClient.ProcessEventAsync += ProcessEventHandler;
            _eventProcessorClient.ProcessErrorAsync += ProcessErrorHandler;
        }

        public Task StartConsumptionAsync()
        {
            return _eventProcessorClient.StartProcessingAsync();
        }

        public Task StopConsumptionAsync()
        {
            return _eventProcessorClient.StopProcessingAsync();
        }

        /*
         * Define the event processing method
         */
        protected async Task ProcessEventHandler(ProcessEventArgs eventArgs)
        {
            string partitionId = eventArgs.Partition.PartitionId;

            try
            {
                StockLevelChangedEvent change = eventArgs
                    .Data.EventBody.ToObjectFromJson<StockLevelChangedEvent>()!;

                Console.WriteLine($"RECEIVER: Received event from partition {partitionId}, with (SeqNum: {eventArgs.Data.SequenceNumber}, Sku: {change.Sku}, QuantityOnHand: {change.QuantityOnHand}, Lsn: {change.Lsn})");

                StockLevelResult result = await _stockLevelRepository.TryApplyChangeAsync(change);

                if (result.Applied)
                {
                    Console.WriteLine($"RECEIVER: ==> Stock of {change.Sku} set to {result.QuantityOnHand} ({change.Reason})");
                }
                else if (change.Lsn == result.LastAppliedLsn)
                {
                    Console.WriteLine($"RECEIVER: ==> Lsn {change.Lsn} already applied on {change.Sku}, duplicate skipped ({result.QuantityOnHand} on hand)");
                }
                else
                {
                    /*
                     * Unlike with deltas, nothing is lost: the stored state is newer and already includes this change
                     */
                    Console.WriteLine($"RECEIVER: ==> Lsn {change.Lsn} < last applied {result.LastAppliedLsn} on {change.Sku}, stale change skipped ({result.QuantityOnHand} on hand)");
                }
            }
            catch (Exception ex)
            {
                /*
                 * For brevity, failed events are logged and not retried
                 */
                Console.WriteLine($"RECEIVER: Processing failed: {ex.Message}");
            }

            await CheckpointIfThresholdReachedAsync(eventArgs, partitionId);
        }

        /*
         * Update the checkpoint store every _checkpointThreshold events of the partition,
         * handlers of a given partition are invoked sequentially
         */
        private async Task CheckpointIfThresholdReachedAsync(ProcessEventArgs eventArgs, string partitionId)
        {
            int checkpointCounter = _checkpointCounters.AddOrUpdate(partitionId, 1, (_, c) => c + 1);

            if (checkpointCounter >= _checkpointThreshold)
            {
                await eventArgs.UpdateCheckpointAsync();
                _checkpointCounters[partitionId] = 0;
                Console.WriteLine($"RECEIVER: ==> Checkpointed partition {partitionId}");
            }
        }

        /*
         * Define the Error Handler Method
         */
        protected Task ProcessErrorHandler(ProcessErrorEventArgs eventArgs)
        {
            Console.WriteLine($"RECEIVER: Partition '{eventArgs.PartitionId}': an unhandled exception was encountered. This was not expected to happen.");
            Console.WriteLine($"RECEIVER: {eventArgs.Exception.Message}");
            return Task.CompletedTask;
        }
    }
}
