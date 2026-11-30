# Azure Event Hubs Idempotent Processing Sample

A set of sample C# console apps demonstrating techniques for implementing idempotent event processing with Azure Event Hubs, using the Event Hubs SDK.

Event Hubs consumers get an at-least-once delivery guarantee, the same event can reach a handler more than once:
- When sending: a producer retries a send and the event is stored twice
- When receiving: events processed after the last checkpoint are replayed when the consumer restarts

Each console app of the sample demonstrates one technique for making the processing logic idempotent:

| # | Technique | Project |
|---|-----------|---------|
| 1 | [Remember What You Processed](https://blog.techdominator.com/article/idempotent-event-processing-with-azure-event-hubs-part-2-remember-what-you-processed.html) | `IdempotencyTechnique1` |
| 2 | Rely on Natural State | `IdempotencyTechnique2` |
| 3 | Remember Where You Left Off | `IdempotencyTechnique3` |
| 4 | Use Declarative Events | `IdempotencyTechnique4` |

This example is discussed in the [Idempotent Event Processing With Azure Event Hubs](https://blog.techdominator.com/article/idempotent-event-processing-with-azure-event-hubs-part-1.html) blog post series:
- [Part 1](https://blog.techdominator.com/article/idempotent-event-processing-with-azure-event-hubs-part-1.html): introduces the problem and the techniques
- [Part 2: Remember What You Processed](https://blog.techdominator.com/article/idempotent-event-processing-with-azure-event-hubs-part-2-remember-what-you-processed.html): discusses Technique 1

## Pre-Requisites
- [Visual Studio 2026](https://visualstudio.microsoft.com/downloads/) or Alternatively [VS Code](https://code.visualstudio.com/) with the [C# Dev Kit Extension](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.csdevkit)
- [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0), the console apps target `net11.0`
- [Powershell 7](https://learn.microsoft.com/en-us/powershell/scripting/install/install-powershell?view=powershell-7.5)
- [Azure CLI](https://learn.microsoft.com/en-us/cli/azure/install-azure-cli?view=azure-cli-latest)
- [Azure Subscription](https://azure.microsoft.com/en-us/pricing/purchase-options/azure-account), with the [`Owner`](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/privileged#owner) role, or the [`Contributor`](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/privileged#contributor) and [`User Access Administrator`](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/privileged#user-access-administrator) roles, since the terraform project creates role assignments
- [Terraform](https://developer.hashicorp.com/terraform/tutorials/azure-get-started/install-cli)

### Optional
The following tools are not needed to run the console apps, they help inspect the state the consumers leave behind:
- [Redis Insight](https://redis.io/insight/) version 3.2.0 or later, to inspect the processed events store of Technique 1 in Azure Managed Redis
- [Microsoft Azure Storage Explorer](https://azure.microsoft.com/en-us/products/storage/storage-explorer/), to inspect the Azure Tables of Techniques 2, 3 and 4

## Setup Overview

All the Azure resources of the sample are created in the `rg-test-azure-event-hubs-idempotent-processing` resource group. Each technique has its own console application and its own setup, described below.

### Technique 1: Remember What You Processed

The following diagram shows the setup of the first technique, discussed in [Part 2](https://blog.techdominator.com/article/idempotent-event-processing-with-azure-event-hubs-part-2-remember-what-you-processed.html) of the blog post series:

![Sample Overview Idempotency Technique 1](doc-images/BlogSamples-IdempotencyTechnique1Overview.drawio.png)

The `IdempotencyTechnique1` console application runs a sender and a consumer concurrently, both connected to the `technique1-topic` Event Hub (3 partitions, 1 day retention) of the `evh-test-main-eventhub-ns-67fd` namespace:
- `EventSender` uses an `EventHubProducerClient` to send and resend orders on key presses
- `EventConsumer` uses an `EventProcessorClient` to pull events through the `technique1-consumer` consumer group

For each received order, the `EventConsumer` interacts with the following elements:
- **Processed Events Store:** the `amr-evh-idem-67fd` Azure Managed Redis instance, storing the `MessageId` of each processed event with a 25 hours TTL, restarted each time a duplicate is skipped
- **FakeEmailSender:** stands in for an email provider, sending the order confirmation email is the side effect that should not happen twice
- **Checkpoint Store:** the `technique1-checkpoint` blob container of the `stevhidemcheckpoint67fd` storage account, updated every 2 events per partition

The main user's principal is granted the following accesses to allow running the sample without secrets, by using Entra ID Authentication:
- [`Azure Event Hubs Data Sender`](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/analytics#azure-event-hubs-data-sender) on the Event Hubs namespace
- [`Azure Event Hubs Data Receiver`](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/analytics#azure-event-hubs-data-receiver) on the Event Hubs namespace
- [`Storage Blob Data Owner`](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/storage#storage-blob-data-owner) on the checkpoint storage account
- `default` Redis access policy assignment on the Azure Managed Redis database

Key based access is disabled on every resource of the sample: local (SAS) authentication on the Event Hubs namespace, shared key access on both storage accounts, and access keys on the Azure Managed Redis database. Entra ID is the only way in.

### Technique 2: Rely on Natural State

The following diagram shows the setup of the second technique:

![Sample Overview Idempotency Technique 2](doc-images/BlogSamples-IdemPotentTechnique2Overview.drawio.png)

The `IdempotencyTechnique2` console application runs a sender and a consumer concurrently, both connected to the `technique2-topic` Event Hub (3 partitions, 1 day retention) of the same `evh-test-main-eventhub-ns-67fd` namespace:
- `EventSender` uses an `EventHubProducerClient` to send and resend orders on key presses
- `EventConsumer` uses an `EventProcessorClient` to pull events through the `technique2-consumer` consumer group

For each received order, the `EventConsumer` interacts with the following elements:
- **Orders Table:** the `orders` table of the `stevhidemstate67fd` storage account, which holds the natural state of the consumer. Each order is stored as an entity keyed by its `OrderId`, and the table rejects a second insert of the same order
- **Checkpoint Store:** the `technique2-checkpoint` blob container of the `stevhidemcheckpoint67fd` storage account, updated every 2 events per partition

There is no dedicated deduplication store: the orders table is both the state the consumer produces and the record of what it already processed.

In addition to the Technique 1 accesses, the main user's principal is granted [`Storage Table Data Contributor`](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/storage#storage-table-data-contributor) on the natural state storage account.

### Technique 3: Remember Where You Left Off

The following diagram shows the setup of the third technique:

![Sample Overview Idempotency Technique 3](doc-images/BlogSamples-IdemPotentTechnique3Overview.drawio.png)

The `IdempotencyTechnique3` console application runs a sender and a consumer concurrently, both connected to the `technique3-topic` Event Hub (3 partitions, 1 day retention) of the same `evh-test-main-eventhub-ns-67fd` namespace:
- `EventSender` uses an `EventHubProducerClient` to send, resend and send out of order stock adjustments on key presses
- `EventConsumer` uses an `EventProcessorClient` to pull events through the `technique3-consumer` consumer group

For each received stock adjustment, the `EventConsumer` interacts with the following elements:
- **Inventory Table:** the `inventory` table of the `stevhidemstate67fd` storage account, which holds the stock of each product keyed by its `Sku`. Each product also stores the `LastAppliedLsn`, the position of the last adjustment applied to it
- **Checkpoint Store:** the `technique3-checkpoint` blob container of the `stevhidemcheckpoint67fd` storage account, updated every 2 events per partition

There is no dedicated deduplication store: each product remembers where the consumer is at, in the same entity as its stock.

The main user's principal uses the same accesses as Technique 2, the inventory table lives in the natural state storage account on which [`Storage Table Data Contributor`](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/storage#storage-table-data-contributor) is granted.

### Technique 4: Use Declarative Events

The following diagram shows the setup of the fourth technique:

![Sample Overview Idempotency Technique 4](doc-images/BlogSamples-IdempotencyTechnique4Overview.drawio.png)

The `IdempotencyTechnique4` console application runs a sender and a consumer concurrently, both connected to the `technique4-topic` Event Hub (3 partitions, 1 day retention) of the same `evh-test-main-eventhub-ns-67fd` namespace:
- `EventSender` uses an `EventHubProducerClient` to send, resend and send out of order stock level changes on key presses
- `EventConsumer` uses an `EventProcessorClient` to pull events through the `technique4-consumer` consumer group

For each received stock level change, the `EventConsumer` interacts with the following elements:
- **Stock Levels Table:** the `stocklevels` table of the `stevhidemstate67fd` storage account, which holds the stock of each product keyed by its `Sku`. Each product also stores the `LastAppliedLsn`, the position of the last change applied to it
- **Checkpoint Store:** the `technique4-checkpoint` blob container of the `stevhidemcheckpoint67fd` storage account, updated every 2 events per partition

There is no dedicated deduplication store: each event carries the final stock of the product, which replaces the stored one, and each product remembers the `Lsn` of the last change applied to it.

The main user's principal uses the same accesses as Technique 2, the stock levels table lives in the natural state storage account on which [`Storage Table Data Contributor`](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/storage#storage-table-data-contributor) is granted.

## Console Apps Overview

### IdempotencyTechnique1

The console app deduplicates events by remembering the `MessageId` of the events it already processed. It uses the following NuGet packages:
- [`Azure.Messaging.EventHubs`](https://www.nuget.org/packages/Azure.Messaging.EventHubs/) to send events
- [`Azure.Messaging.EventHubs.Processor`](https://www.nuget.org/packages/Azure.Messaging.EventHubs.Processor/) and [`Azure.Storage.Blobs`](https://www.nuget.org/packages/Azure.Storage.Blobs/) to consume events and checkpoint in blob storage
- [`Microsoft.Azure.StackExchangeRedis`](https://www.nuget.org/packages/Microsoft.Azure.StackExchangeRedis/) to connect to Azure Managed Redis with Entra ID
- [`Azure.Identity`](https://www.nuget.org/packages/Azure.Identity/) to authenticate with `DefaultAzureCredential`

On the sending side, the `EventSender`:
- Sends a random `OrderPlaced` event when `s` is pressed, assigning a new GUID as `MessageId`, which is the deduplication key
- Resends an already sent order when `r` is pressed, with the same body and the same `MessageId`, simulating a producer retry after a lost acknowledgment. Event Hubs stores it as a new event with its own sequence number
- Uses the order id as partition key, so a resent order lands in the same partition as the original

On the receiving side, the `EventConsumer` performs the following for each received event:

1. Check in the `ProcessedEventsStore` if the `MessageId` was already recorded, with a Redis `EXPIRE` that also restarts its TTL. If yes the event is skipped
1. Send the order confirmation email with the `FakeEmailSender`
1. Record the `MessageId` in the `ProcessedEventsStore`, with a Redis `SET NX` and a TTL
1. Checkpoint the partition when `checkpointThreshold` events were handled since its last checkpoint

When `q` is pressed, the console app stops gracefully **without a final checkpoint.** Events handled since the last checkpoint of their partition are replayed on the next run and skipped by the consumer, which demonstrates duplicates while receiving.

The checkpoint frequency and the TTL of recorded `MessageId` values can be tweaked in `Program.cs`:

```csharp
/*
 * The TTL starts when an event is first processed, and restarts each time a duplicate is skipped.
 * It must exceed both:
 *   The event hub retention (1 day), so that a replay of an already processed event is skipped
 *   The producer retry window, so that the key still exists when the last duplicate first arrives
 * The sample resends within a run, so 25 hours covers both
 */
TimeSpan processedEventTtl = TimeSpan.FromHours(25);

/*
 * Checkpoint every n events per partition
 */
const int checkpointThreshold = 2;
```

The TTL is restarted when a duplicate is skipped because a resent event is retained by the event hub from its own enqueue time, not from the original's. Without the refresh, a duplicate enqueued 20 hours after the original and replayed 6 hours later would find the key expired, and send a duplicate email.

> Note that the email and the processed events store can't be updated in the same transaction: a crash after the email is sent and before the `MessageId` is recorded sends a duplicate email on replay.

### IdempotencyTechnique2

The console app deduplicates events by relying on the natural state of the consumer: the orders it stores. It uses the following NuGet packages:
- [`Azure.Messaging.EventHubs`](https://www.nuget.org/packages/Azure.Messaging.EventHubs/) to send events
- [`Azure.Messaging.EventHubs.Processor`](https://www.nuget.org/packages/Azure.Messaging.EventHubs.Processor/) and [`Azure.Storage.Blobs`](https://www.nuget.org/packages/Azure.Storage.Blobs/) to consume events and checkpoint in blob storage
- [`Azure.Data.Tables`](https://www.nuget.org/packages/Azure.Data.Tables/) to store orders in Azure Table storage
- [`Azure.Identity`](https://www.nuget.org/packages/Azure.Identity/) to authenticate with `DefaultAzureCredential`

On the sending side, the `EventSender`:
- Sends a random `OrderPlaced` event when `s` is pressed. No `MessageId` is assigned: the `OrderId` in the event body is the deduplication key, so the consumer doesn't rely on any event metadata
- Resends an already sent order when `r` is pressed, with the same body, simulating a producer retry after a lost acknowledgment. Event Hubs stores it as a new event with its own sequence number, carrying the same `OrderId`
- Uses the order id as partition key, so a resent order lands in the same partition as the original

On the receiving side, the `EventConsumer` performs the following for each received event:

1. Insert the order in the orders table through the `OrderRepository`, as an entity with the `OrderId` as `PartitionKey` and a constant `RowKey`
1. If the table rejects the insert with `409 Conflict` (`EntityAlreadyExists`), the order is already stored and the event is skipped
1. Checkpoint the partition when `checkpointThreshold` events were handled since its last checkpoint

There is no check before the write: the insert is the check, and it is atomic. Since the deduplication key is written in the same operation as the state change, there is no failure window between processing an event and recording it, unlike Technique 1.

When `q` is pressed, the console app stops gracefully **without a final checkpoint.** Events handled since the last checkpoint of their partition are replayed on the next run and rejected by the orders table, which demonstrates duplicates while receiving.

The checkpoint frequency can be tweaked in `Program.cs`:

```csharp
/*
 * Checkpoint every n events per partition
 */
const int checkpointThreshold = 2;
```

> Note that Table storage has no decimal type, the order total is stored as a `double` for brevity. A production consumer should store amounts in minor units (cents) as an `Int64`, or as a string.

### IdempotencyTechnique3

The console app deduplicates events by remembering, for each product, the position of the last change applied to it. It uses the following NuGet packages:
- [`Azure.Messaging.EventHubs`](https://www.nuget.org/packages/Azure.Messaging.EventHubs/) to send events
- [`Azure.Messaging.EventHubs.Processor`](https://www.nuget.org/packages/Azure.Messaging.EventHubs.Processor/) and [`Azure.Storage.Blobs`](https://www.nuget.org/packages/Azure.Storage.Blobs/) to consume events and checkpoint in blob storage
- [`Azure.Data.Tables`](https://www.nuget.org/packages/Azure.Data.Tables/) to store the product stocks in Azure Table storage
- [`Azure.Identity`](https://www.nuget.org/packages/Azure.Identity/) to authenticate with `DefaultAzureCredential`

The events are `StockAdjustedEvent` records emitted by an inventory system. Each one carries a relative `Delta` (a restock adds units, a sale removes units), so applying it twice corrupts the stock. Each one also carries an `Lsn`, a monotonic ordering value supplied by the producer. It stands in for the [SQL Server CDC log sequence number](https://learn.microsoft.com/en-us/sql/relational-databases/system-tables/cdc-capture-instance-ct-transact-sql) (`__$start_lsn`) of the change, and is simulated with clock ticks so that it keeps increasing across runs.

On the sending side, the `EventSender`:
- Sends a random stock adjustment of a random product when `s` is pressed, with a new `Lsn`
- Resends an already sent adjustment when `r` is pressed, with the same body and `Lsn`, simulating a producer retry after a lost acknowledgment. Event Hubs stores it as a new event with its own sequence number
- Sends two adjustments of the same product out of order when `o` is pressed, the newer one first, simulating a change that reaches the event hub after a newer one
- Uses the `Sku` as partition key, so the adjustments of a product land in the same partition and are received in the order they were sent

On the receiving side, the `EventConsumer` performs the following for each received event, through the `ProductStockRepository`:

1. Read the product entity, keyed by its `Sku`, from the inventory table
1. If the `Lsn` of the adjustment is lower or equal to the stored `LastAppliedLsn`, the adjustment is already applied and the event is skipped
1. Otherwise apply the `Delta` and store the new `LastAppliedLsn` in the same entity, with a write conditional on the `ETag` read in step 1 (or an insert for a new product)
1. Checkpoint the partition when `checkpointThreshold` events were handled since its last checkpoint

The stock and the `Lsn` are written in the same operation, so there is no failure window between applying an adjustment and recording it. The conditional write makes the check and the write behave as one atomic step: if another writer updated the product in between, the write fails with `412 Precondition Failed` (or `409 Conflict` for a new product), and the repository reads the product again and re-evaluates the `Lsn`.

When `q` is pressed, the console app stops gracefully **without a final checkpoint.** Events handled since the last checkpoint of their partition are replayed on the next run and their `Lsn` is found already applied, which demonstrates duplicates while receiving.

The checkpoint frequency can be tweaked in `Program.cs`:

```csharp
/*
 * Checkpoint every n events per partition
 */
const int checkpointThreshold = 2;
```

> Note that this technique relies on the producer publishing the changes of an entity in order. An adjustment that reaches the event hub after a newer one of the same product is skipped as already applied, and its delta is lost. The `o` key demonstrates this case.

### IdempotencyTechnique4

The console app makes the processing idempotent by sending declarative events: each event carries the resulting state of a product, not the change to apply. It uses the following NuGet packages:
- [`Azure.Messaging.EventHubs`](https://www.nuget.org/packages/Azure.Messaging.EventHubs/) to send events
- [`Azure.Messaging.EventHubs.Processor`](https://www.nuget.org/packages/Azure.Messaging.EventHubs.Processor/) and [`Azure.Storage.Blobs`](https://www.nuget.org/packages/Azure.Storage.Blobs/) to consume events and checkpoint in blob storage
- [`Azure.Data.Tables`](https://www.nuget.org/packages/Azure.Data.Tables/) to store the product stocks in Azure Table storage
- [`Azure.Identity`](https://www.nuget.org/packages/Azure.Identity/) to authenticate with `DefaultAzureCredential`

The events are `StockLevelChangedEvent` records emitted by an inventory system. Unlike the relative `Delta` of Technique 3, each one carries the `QuantityOnHand`, the stock of the product after the change. Applying the same event twice leaves the same stock, and an event skipped because a newer one was already applied loses nothing, since the newer one already contains it. Each event also carries an `Lsn`, the same monotonic ordering value as Technique 3, standing in for the [SQL Server CDC log sequence number](https://learn.microsoft.com/en-us/sql/relational-databases/system-tables/cdc-capture-instance-ct-transact-sql) (`__$start_lsn`) and simulated with clock ticks. It prevents an older or duplicated event from rolling the stock back to an older state.

On the sending side, the `EventSender`:
- Owns the stock of each product, the source of truth, starting at 100 units per product on every run
- Applies a random restock or sale to a random product when `s` is pressed, and sends the resulting stock with a new `Lsn`
- Resends an already sent change when `r` is pressed, with the same body and `Lsn`, simulating a producer retry after a lost acknowledgment. Event Hubs stores it as a new event with its own sequence number
- Makes two changes to the same product when `o` is pressed and sends the newer one first, simulating a change that reaches the event hub after a newer one
- Uses the `Sku` as partition key, so the changes of a product land in the same partition and are received in the order they were sent

On the receiving side, the `EventConsumer` performs the following for each received event, through the `StockLevelRepository`:

1. Read the product entity, keyed by its `Sku`, from the stock levels table
1. If the `Lsn` of the change is lower or equal to the stored `LastAppliedLsn`, the change is a duplicate or a stale event and is skipped
1. Otherwise replace the stock with the `QuantityOnHand` of the event and store the new `LastAppliedLsn` in the same entity, with a write conditional on the `ETag` read in step 1 (or an insert for a new product)
1. Checkpoint the partition when `checkpointThreshold` events were handled since its last checkpoint

As in Technique 3, the stock and the `Lsn` are written in the same operation, and the conditional write makes the check and the write behave as one atomic step: if another writer updated the product in between, the write fails with `412 Precondition Failed` (or `409 Conflict` for a new product), and the repository reads the product again and re-evaluates the `Lsn`.

When `q` is pressed, the console app stops gracefully **without a final checkpoint.** Events handled since the last checkpoint of their partition are replayed on the next run and their `Lsn` is found already applied, which demonstrates duplicates while receiving.

The checkpoint frequency can be tweaked in `Program.cs`:

```csharp
/*
 * Checkpoint every n events per partition
 */
const int checkpointThreshold = 2;
```

> Note that, unlike Technique 3, an out of order change is no longer a loss: it is skipped as stale, and the newer change already applied carries the final stock. The `o` key demonstrates this case.

## How to use
### 1. Create Azure Resources
Azure Resources for this sample can be created via the terraform project under `azure-resources`:
1. `cd azure-resources`
2. `terraform init`
3. `terraform apply -var subscription="<AZURE SUBSCRIPTION ID>" -var user_principal_id="<USER PRINCIPAL ID>"`

Terraform will ask for confirmation before applying the infrastructure resources.

The subscription id and the user principal id of the logged-in Azure CLI account can be retrieved with:

```ps1
az account show --query id --output tsv
az ad signed-in-user show --query id --output tsv
```

> Note that the resource names defined in terraform are also set as constants at the top of each console app's `Program.cs`. If you change a name in terraform, for example because it is already taken, update the matching constant.

### 2. Authenticate via Azure CLI
The console apps use `DefaultAzureCredential`, which picks up your Azure CLI login automatically:

```ps1
az login
```

Ensure the logged-in account is the same principal whose ID was passed to `user_principal_id` during `terraform apply`, so that the role assignments apply.

### 3. Run Technique 1
The `AzureEventHubsIdempotentProcessing.slnx` solution contains one console application per technique. Run the `IdempotencyTechnique1` console app by setting it as startup project and pressing F5 in Visual Studio, or with:

```bash
dotnet run --project IdempotencyTechnique1
```

Once the app is ready:
1. Press `s` a few times to send orders
1. Press `r` to resend an already sent order
1. Press `q` to quit
1. Run the app again to observe the replay of the events that were not checkpointed

The console app should display an output similar to the following:

![Console App Output IdempotencyTechnique1](doc-images/IdempotencyTechnique1.Run.png)

1. **App ready:** the processor started and the console waits for key presses (`s` send, `r` resend, `q` quit)
2. **Sending messages:** each `s` sends a new order with a fresh `MessageId`
3. **Re-sending a message:** `r` sends an already sent order again with the same body and `MessageId`
4. **Events processed:** first time a `MessageId` is seen, the confirmation email is sent, then the `MessageId` is recorded in Redis
5. **Events already processed:** the `MessageId` is already in Redis, so the event is skipped and no duplicate email is sent. The top one is a replay of an event from an earlier run that was not checkpointed, the bottom one is the re-sent order from step 3
6. **Exiting:** `q` stops the processor gracefully and the process exits with code 0 (this line is printed by the run wrapper, not by the app)

### 4. Run Technique 2

Run the `IdempotencyTechnique2` console app by setting it as startup project and pressing F5 in Visual Studio, or with:

```bash
dotnet run --project IdempotencyTechnique2
```

Once the app is ready:
1. Press `s` a few times to send orders
1. Press `r` to resend an already sent order
1. Press `q` to quit
1. Run the app again to observe the replay of the events that were not checkpointed

The console app should display an output similar to the following:

![Console App Output IdempotencyTechnique2](doc-images/IdempotencyTechnique2.Run.png)

1. **App ready:** the processor started and the console waits for key presses (`s` send, `r` resend, `q` quit)
2. **Sending messages:** each `s` sends a new order with a fresh `OrderId`
3. **Re-sending a message:** `r` sends an already sent order again with the same body and `OrderId`
4. **Orders stored:** the first insert of an `OrderId` succeeds and the order is stored in the orders table
5. **Orders already stored:** the orders table rejects the insert, so the event is skipped. The top one is a replay of an event from an earlier run that was not checkpointed, the bottom one is the re-sent order from step 3
6. **Exiting:** `q` stops the processor gracefully and the process exits with code 0 (this line is printed by the run wrapper, not by the app)

### 5. Run Technique 3

Run the `IdempotencyTechnique3` console app by setting it as startup project and pressing F5 in Visual Studio, or with:

```bash
dotnet run --project IdempotencyTechnique3
```

Once the app is ready:
1. Press `s` a few times to send stock adjustments
1. Press `r` to resend an already sent adjustment
1. Press `o` to send two adjustments of the same product out of order
1. Press `q` to quit
1. Run the app again to observe the replay of the events that were not checkpointed

The console app should display an output similar to the following:

![Console App Output IdempotencyTechnique3](doc-images/IdempotencyTechnique3.Run.png)

1. **App ready:** the processor started and the console waits for key presses (`s` send, `r` resend, `o` out of order, `q` quit)
2. **Sending adjustments:** each `s` sends a new adjustment of a random product with a fresh `Lsn`
3. **Re-sending an adjustment:** `r` sends an already sent adjustment again with the same body and `Lsn`
4. **Sending out of order:** `o` sends a newer adjustment of a product, then an older one of the same product
5. **Adjustments applied:** the `Lsn` is greater than the `LastAppliedLsn` of the product, so the delta is applied and the new `Lsn` is stored with the stock
6. **Adjustments already applied:** the `Lsn` is equal to the `LastAppliedLsn` of the product, so the event is skipped and the stock is unchanged. The top one is a replay of an event from an earlier run that was not checkpointed, the bottom one is the re-sent adjustment from step 3
7. **Older adjustment skipped:** the older adjustment from step 4 arrives after the newer one, its `Lsn` is lower than the `LastAppliedLsn`, so it is skipped and its delta is lost
8. **Exiting:** `q` stops the processor gracefully and the process exits with code 0 (this line is printed by the run wrapper, not by the app)

### 6. Run Technique 4

Run the `IdempotencyTechnique4` console app by setting it as startup project and pressing F5 in Visual Studio, or with:

```bash
dotnet run --project IdempotencyTechnique4
```

Once the app is ready:
1. Press `s` a few times to send stock level changes
1. Press `r` to resend an already sent change
1. Press `o` to send two changes of the same product out of order
1. Press `q` to quit
1. Run the app again to observe the replay of the events that were not checkpointed

The console app should display an output similar to the following:

![Console App Output IdempotencyTechnique4](doc-images/IdempotencyTechnique4.Run.png)

1. **App ready:** the processor started and the console waits for key presses (`s` send, `r` resend, `o` out of order, `q` quit)
2. **Sending changes:** each `s` changes the stock of a random product and sends its resulting `QuantityOnHand` with a fresh `Lsn`
3. **Re-sending a change:** `r` sends an already sent change again with the same body and `Lsn`
4. **Sending out of order:** `o` sends a newer stock level of a product, then an older one of the same product
5. **Changes applied:** the `Lsn` is greater than the `LastAppliedLsn` of the product, so the stock is replaced by the `QuantityOnHand` of the event and the new `Lsn` is stored with it
6. **Duplicates skipped:** the `Lsn` is equal to the `LastAppliedLsn` of the product, so the event is skipped and the stock is unchanged. The top one is a replay of an event from an earlier run that was not checkpointed, the bottom one is the re-sent change from step 3
7. **Stale change skipped:** the older change from step 4 arrives after the newer one, its `Lsn` is lower than the `LastAppliedLsn`, so it is skipped. Nothing is lost: the stock already reflects it, through the newer change
8. **Exiting:** `q` stops the processor gracefully and the process exits with code 0 (this line is printed by the run wrapper, not by the app)

### 7. (Optional) Inspect Redis with Redis Insight

The processed events store of Technique 1 can be inspected with Redis Insight. Access keys are disabled on the `amr-evh-idem-67fd` Azure Managed Redis instance, Redis Insight connects with Microsoft Entra ID, using the `default` access policy assigned to the main user's principal by terraform.

Follow the official [Connect to Azure Managed Redis with Redis Insight](https://learn.microsoft.com/en-us/azure/redis/how-to-redis-access-data#connect-to-azure-managed-redis-with-redis-insight) how-to:
1. On the **Redis Databases** tab, select **+ Connect existing database**, then **Azure Managed Redis**
1. Sign in with the same account as the Azure CLI
1. Select the subscription, then the `amr-evh-idem-67fd` instance, and select **Add database**

> Note that Entra ID sign-in requires a [one-time setup per Azure tenant](https://github.com/redis/RedisInsight/blob/main/docs/azure-setup.md), which may need an administrator of the tenant.

Each processed event is stored as a key with the following format, and expires 25 hours after it was recorded or after its last skipped duplicate:

```
evh-test-main-eventhub-ns-67fd.servicebus.windows.net|technique1-topic|technique1-consumer|processed|<MessageId>
```

### 8. (Optional) Inspect Azure Tables with Azure Storage Explorer

The natural state of Techniques 2, 3 and 4 can be inspected with Azure Storage Explorer. Follow the official [Get started with Storage Explorer](https://learn.microsoft.com/en-us/azure/storage/storage-explorer/vs-azure-tools-storage-manage-with-storage-explorer) how-to to sign in to Azure with the same account as the Azure CLI, then browse to the `stevhidemstate67fd` storage account, under **Tables**:
- `orders`: one entity per order stored by Technique 2, with the `OrderId` as `PartitionKey`
- `inventory`: one entity per product of Technique 3, with its `QuantityOnHand` and `LastAppliedLsn`
- `stocklevels`: one entity per product of Technique 4, with its `QuantityOnHand` and `LastAppliedLsn`

Shared key access is disabled on the storage account, so Storage Explorer must use Microsoft Entra ID authentication, through the [`Storage Table Data Contributor`](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/storage#storage-table-data-contributor) role of the main user's principal.

## Notes

### Globally Unique Resource Names
Some of the Azure resource names of the sample must be unique across all of Azure, since they are part of public DNS endpoints. If one of them is already taken, rename it in the terraform project and update the matching constant in the console app's `Program.cs`:
- `evh-test-main-eventhub-ns-67fd`: the Event Hubs namespace
- `amr-evh-idem-67fd`: the Azure Managed Redis instance
- `stevhidemcheckpoint67fd`: the checkpoint storage account
- `stevhidemstate67fd`: the natural state storage account of Techniques 2, 3 and 4

The other resources, such as the resource group, the Event Hubs and the blob containers, only need to be unique within their parent scope and can be renamed freely.

### Caveats
The console apps keep the consumer logic short to focus on the idempotency techniques, and take shortcuts a production consumer shouldn't:
- **Error handler:** `ProcessErrorHandler` logs every error as unexpected. The processor reports its own errors there, such as a lost partition ownership or a transient service failure, which are expected occasionally, especially when several consumer instances run. Exceptions thrown by the event handler don't reach it.
- **Checkpoint counters:** the per partition counters are kept in memory and are not reset when a partition is handed over to another consumer, so the checkpoint cadence drifts after an ownership change. Handling `PartitionClosingAsync` would reset them.
- **Region in endpoints:** all resources are created in the region of the terraform `location` variable (`swedencentral` by default). The Azure Managed Redis endpoint includes that region (`amr-evh-idem-67fd.swedencentral.redis.azure.net`) and is hard-coded in the `redisEndpoint` constant of `IdempotencyTechnique1/Program.cs`: changing `location` requires updating it. The Event Hubs and storage endpoints used by all four console apps don't include the region and need no change.
- **Technique 1 concurrent duplicates:** the `IsProcessedAsync` check and the email aren't atomic. When partition ownership changes, two consumers can both find the `MessageId` unrecorded and both send the email before either one records it. `SET NX` only keeps the first record, it doesn't stop the second email, and its return value is not used by the sample. The sample runs a single consumer and doesn't demonstrate it.
- **Technique 1 TTL and producer retries:** restarting the TTL on each skipped duplicate covers replays, but not a duplicate that first arrives after the key expired. The TTL must exceed the longest delay between an event and its last producer retry.
- **Technique 2 failure window:** the orders table closes the failure window only because inserting the order is the single side effect. Adding another side effect after the insert, such as sending an email, brings back the failure window of Technique 1.
- **Technique 2 concurrent duplicates:** the orders table also rejects an order inserted concurrently by two consumers, which can happen when partition ownership changes, but the sample runs a single consumer and doesn't demonstrate it. Since the order id is the partition key, an order and its resent duplicate always land in the same partition and are handled sequentially.
- **Technique 3 ordering:** the `Lsn` is only meaningful if the producer publishes the changes of a product in order and the consumer receives them in order. The `Sku` partition key guarantees the second part, the first part is the producer's responsibility.
- **Technique 3 concurrent writes:** the `ETag` conditional write and its retry only matter when two consumers write the same product concurrently, during a partition ownership change. The sample runs a single consumer and doesn't demonstrate it.
- **Technique 4 source stock:** the `EventSender` keeps the source stock in memory and restarts it at 100 units per product on every run. The first change of a product in a run replaces whatever the consumer stored in an earlier run, since its `Lsn` is newer. This is expected with declarative events, the producer is the source of truth, but it makes the stock jump between runs.
- **Technique 4 concurrent writes:** as in Technique 3, the `ETag` conditional write and its retry only matter during a partition ownership change, and the sample doesn't demonstrate it.

### Azure Resources Cleanup
After finishing using the sample, remember **to remove the azure resources** to avoid incurring unnecessary costs on your Azure Subscription.

This can be done with Terraform by running:
```bash
terraform destroy -var subscription="<AZURE SUBSCRIPTION ID>" -var user_principal_id="<USER PRINCIPAL ID>"
```

## Contributing

Please checkout [the contribution guidelines](../CONTRIBUTING.md) for contributing.
