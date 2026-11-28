provider "azurerm" {
  subscription_id     = var.subscription
  storage_use_azuread = true

  features {}
}

provider "azapi" {}
