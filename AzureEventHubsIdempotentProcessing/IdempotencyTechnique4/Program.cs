using Azure.Data.Tables;
using Azure.Identity;
using Azure.Messaging.EventHubs;
using Azure.Messaging.EventHubs.Producer;
using Azure.Storage.Blobs;
using IdempotencyTechnique4;

const string eventHubNamespace = "evh-test-main-eventhub-ns-67fd.servicebus.windows.net";
const string eventHub = "technique4-topic";
const string consumerGroup = "technique4-consumer";
const string checkpointContainerUri = "https://stevhidemcheckpoint67fd.blob.core.windows.net/technique4-checkpoint";
const string stockLevelsTableEndpoint = "https://stevhidemstate67fd.table.core.windows.net";
const string stockLevelsTable = "stocklevels";

/*
 * Checkpoint every n events per partition
 */
const int checkpointThreshold = 2;

string[] skus = [
    "SKU-KEYBOARD",
    "SKU-MOUSE",
    "SKU-MONITOR",
    "SKU-HEADSET"
];

DefaultAzureCredential credential = new(new DefaultAzureCredentialOptions
{
    ExcludeManagedIdentityCredential = true
});

/*
 * Connect to the stock levels table with Entra ID, the table is the natural state of the consumer
 */
TableClient stockLevelsTableClient = new(
    new Uri(stockLevelsTableEndpoint),
    stockLevelsTable,
    credential);

StockLevelRepository stockLevelRepository = new(stockLevelsTableClient);

EventHubProducerClient evhProducer = new(
    eventHubNamespace,
    eventHub,
    credential);

BlobContainerClient storageClient = new(
    new Uri(checkpointContainerUri),
    credential);

EventProcessorClient processor = new(
    storageClient,
    consumerGroup,
    eventHubNamespace,
    eventHub,
    credential);

EventSender eventSender = new(evhProducer, skus);

EventConsumer eventConsumer = new(processor, stockLevelRepository, checkpointThreshold);

/*
 * Start event processing in the background
 */

await eventConsumer.StartConsumptionAsync();

Console.WriteLine("Processing events, press 's' to send a random stock change, 'r' to resend an already sent change, 'o' to send two changes out of order, 'q' to quit...");

/*
 * Listen for key presses while the processor consumes events concurrently
 */

while (true)
{
    ConsoleKey key = Console.ReadKey(intercept: true).Key;

    if (key == ConsoleKey.S)
    {
        await eventSender.SendRandomChangeAsync();
    }
    else if (key == ConsoleKey.R)
    {
        await eventSender.ResendRandomChangeAsync();
    }
    else if (key == ConsoleKey.O)
    {
        await eventSender.SendOutOfOrderChangesAsync();
    }
    else if (key == ConsoleKey.Q)
    {
        break;
    }
}

/*
 * Stop gracefully without a final checkpoint: events processed since the last checkpoint
 * of their partition are replayed on the next run, and their Lsn is found already applied: the
 * stock isn't rolled back to an older state while the replay catches up
 * (with checkpointThreshold = 1 every event is checkpointed, so nothing is replayed)
 */

await eventConsumer.StopConsumptionAsync();
await eventSender.DisposeAsync();
