resource "azurerm_eventhub_namespace" "main_eventhub_namespace" {
  name                          = "evh-test-main-eventhub-ns-67fd"
  resource_group_name           = azurerm_resource_group.main_resource_group.name
  location                      = var.location
  sku                           = "Standard"
  capacity                      = 1
  local_authentication_enabled  = false
  auto_inflate_enabled          = false
  public_network_access_enabled = true
  identity {
    type = "SystemAssigned"
  }
}

resource "azurerm_eventhub" "main_eventhub_topic" {
  name              = "technique1-topic"
  namespace_id      = azurerm_eventhub_namespace.main_eventhub_namespace.id
  partition_count   = var.partition_count
  message_retention = 1
  status            = "Active"
}

resource "azurerm_eventhub_consumer_group" "main_eventhub_consumer_group" {
  name                = "technique1-consumer"
  namespace_name      = azurerm_eventhub_namespace.main_eventhub_namespace.name
  eventhub_name       = azurerm_eventhub.main_eventhub_topic.name
  resource_group_name = azurerm_resource_group.main_resource_group.name
}

resource "azurerm_role_assignment" "evh_role_assignment_data_sender" {
  scope                = azurerm_eventhub_namespace.main_eventhub_namespace.id
  role_definition_name = "Azure Event Hubs Data Sender"
  principal_id         = var.user_principal_id
}

resource "azurerm_role_assignment" "evh_role_assignment_data_receiver" {
  scope                = azurerm_eventhub_namespace.main_eventhub_namespace.id
  role_definition_name = "Azure Event Hubs Data Receiver"
  principal_id         = var.user_principal_id
}

resource "azurerm_eventhub" "technique2_eventhub_topic" {
  name              = "technique2-topic"
  namespace_id      = azurerm_eventhub_namespace.main_eventhub_namespace.id
  partition_count   = var.partition_count
  message_retention = 1
  status            = "Active"
}

resource "azurerm_eventhub_consumer_group" "technique2_eventhub_consumer_group" {
  name                = "technique2-consumer"
  namespace_name      = azurerm_eventhub_namespace.main_eventhub_namespace.name
  eventhub_name       = azurerm_eventhub.technique2_eventhub_topic.name
  resource_group_name = azurerm_resource_group.main_resource_group.name
}

resource "azurerm_eventhub" "technique3_eventhub_topic" {
  name              = "technique3-topic"
  namespace_id      = azurerm_eventhub_namespace.main_eventhub_namespace.id
  partition_count   = var.partition_count
  message_retention = 1
  status            = "Active"
}

resource "azurerm_eventhub_consumer_group" "technique3_eventhub_consumer_group" {
  name                = "technique3-consumer"
  namespace_name      = azurerm_eventhub_namespace.main_eventhub_namespace.name
  eventhub_name       = azurerm_eventhub.technique3_eventhub_topic.name
  resource_group_name = azurerm_resource_group.main_resource_group.name
}

resource "azurerm_eventhub" "technique4_eventhub_topic" {
  name              = "technique4-topic"
  namespace_id      = azurerm_eventhub_namespace.main_eventhub_namespace.id
  partition_count   = var.partition_count
  message_retention = 1
  status            = "Active"
}

resource "azurerm_eventhub_consumer_group" "technique4_eventhub_consumer_group" {
  name                = "technique4-consumer"
  namespace_name      = azurerm_eventhub_namespace.main_eventhub_namespace.name
  eventhub_name       = azurerm_eventhub.technique4_eventhub_topic.name
  resource_group_name = azurerm_resource_group.main_resource_group.name
}
