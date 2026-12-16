#!/usr/bin/env bash
# EXECUCAO INICIAL UMA VEZ POR AMBIENTE: prepara state remoto e RG da aplicacao via Terraform.
# Nenhum recurso Azure e criado via az CLI; az CLI serve somente para autenticacao/verificacao.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
MODE="${1:---help}"
cd "$ROOT"

usage() {
  cat <<'TXT'
Uso:
  ./scripts/bootstrap.sh --plan     # valida e gera plano local, SEM recursos Azure
  ./scripts/bootstrap.sh --apply    # aplica com confirmacao e migra bootstrap state para Azure Blob
  ./scripts/bootstrap.sh --connect  # em outro clone, conecta ao bootstrap state existente, sem apply
  ./scripts/bootstrap.sh --migrate  # migra somente state local integro para blob AUSENTE

Requer: Azure CLI autenticado (az login), Terraform >=1.8, permissoes RBAC de
criar RG/Storage e atribuir Storage Blob Data Contributor. Sem secrets no Git.
Configuracao opcional: TF_VAR_project (padrao clyvo), TF_VAR_environment (padrao dev),
TF_VAR_location (padrao eastus2). Bootstrap nao concede acesso a pipeline.
TXT
}

case "$MODE" in --plan|--apply|--connect|--migrate) ;; *) usage; exit 0 ;; esac
for cmd in az terraform; do command -v "$cmd" >/dev/null || { echo "ERRO: instale $cmd" >&2; exit 1; }; done
export TF_VAR_subscription_id="${TF_VAR_subscription_id:-$(az account show --query id -o tsv)}"
current_sub="$(az account show --query id -o tsv)"
[[ "$TF_VAR_subscription_id" == "$current_sub" ]] || { echo "ERRO: Azure CLI aponta para outra subscription." >&2; exit 1; }
project="${TF_VAR_project:-clyvo}"
env="${TF_VAR_environment:-dev}"
[[ "$project" =~ ^[a-z][a-z0-9]{1,7}$ && ( "$env" == dev || "$env" == staging || "$env" == prod ) ]] || {
  echo "ERRO: project/environment invalidos; verifique as variaveis Terraform." >&2; exit 1;
}
state_rg="rg-${project}-tfstate-${env}"
app_rg="rg-${project}-${env}"
container="tfstate"
key="bootstrap/${env}.tfstate"

create_backend_files() {
  local storage="$1"
  cat > backend.tf <<'TF'
terraform {
  backend "azurerm" {}
}
TF
  cat > backend.hcl <<CFG
resource_group_name  = "$state_rg"
storage_account_name = "$storage"
container_name       = "$container"
key                  = "$key"
use_azuread_auth     = true
use_cli              = true
subscription_id      = "$TF_VAR_subscription_id"
CFG
}

find_storage() {
  local existing
  existing="$(az storage account list --resource-group "$state_rg" \
    --query "[?tags.purpose=='clyvo-bootstrap'].name" -o tsv)"
  [[ "$(printf '%s\n' "$existing" | sed '/^$/d' | wc -l)" -eq 1 ]] || {
    echo "ERRO: esperado exatamente 1 Storage Account gerenciado pelo bootstrap em $state_rg" >&2; exit 1;
  }
  printf '%s' "$existing"
}

remote_state_absent() {
  local storage="$1" exists
  exists="$(az storage blob exists --auth-mode login --account-name "$storage" --container-name "$container" --name "$key" --query exists -o tsv)"
  [[ "${exists,,}" == "false" ]] || {
    echo "ERRO: state remoto existe (ou consulta inesperada) em $key; nao sobrescrever." >&2
    exit 1
  }
}

require_complete_local_state() {
  local tracked address
  [[ -f terraform.tfstate && ! -f backend.tf && ! -f backend.hcl ]] || {
    echo "ERRO: state local original ausente ou backend ja configurado; nao migre sem reconciliar." >&2; exit 1;
  }
  tracked="$(terraform state list)"
  for address in \
    module.app_resource_group.azurerm_resource_group.app \
    module.state_storage.azurerm_resource_group.state \
    module.state_storage.azurerm_storage_account.state \
    module.state_storage.azapi_resource.state_container \
    module.state_storage.azapi_resource.app_container \
    module.state_storage.azurerm_role_assignment.operator_state; do
    case $'\n'"$tracked"$'\n' in
      *$'\n'"$address"$'\n'*) ;;
      *) echo "ERRO: state local incompleto: $address ausente; nao migre." >&2; exit 1 ;;
    esac
  done
}

# Confere o JSON, as seis instancias gerenciadas, os IDs do ambiente e os outputs.
# Na verificacao pos-init exige tambem copia identica dos enderecos/IDs/outputs e lineage.
# Nenhum conteudo do state e impresso.
verify_migration_state() {
  python3 - "$1" "${2:-}" "$TF_VAR_subscription_id" "$state_rg" "$app_rg" "$storage" "$container" "$key" <<'PY'
import json
import re
import sys

source, destination, sub, state_rg, app_rg, storage, container, key = sys.argv[1:]
expected = {
    'module.app_resource_group.azurerm_resource_group.app': f'/subscriptions/{sub}/resourceGroups/{app_rg}',
    'module.state_storage.azurerm_resource_group.state': f'/subscriptions/{sub}/resourceGroups/{state_rg}',
    'module.state_storage.azurerm_storage_account.state': f'/subscriptions/{sub}/resourceGroups/{state_rg}/providers/Microsoft.Storage/storageAccounts/{storage}',
    'module.state_storage.azapi_resource.state_container': f'/subscriptions/{sub}/resourceGroups/{state_rg}/providers/Microsoft.Storage/storageAccounts/{storage}/blobServices/default/containers/{container}',
    'module.state_storage.azapi_resource.app_container': f'/subscriptions/{sub}/resourceGroups/{state_rg}/providers/Microsoft.Storage/storageAccounts/{storage}/blobServices/default/containers/appstate',
    'module.state_storage.azurerm_role_assignment.operator_state': f'/subscriptions/{sub}/resourceGroups/{state_rg}/providers/Microsoft.Storage/storageAccounts/{storage}/providers/Microsoft.Authorization/roleAssignments/',
}
expected_outputs = {'state_resource_group_name', 'state_storage_account_name', 'state_container_name', 'app_state_container_name', 'app_resource_group_name', 'app_service_state_key', 'bootstrap_state_key'}

def inspect(path):
    with open(path, encoding='utf-8') as handle:
        state = json.load(handle)
    if state.get('version') != 4 or not state.get('lineage') or not isinstance(state.get('serial'), int):
        raise ValueError('formato, lineage ou serial invalido')
    managed = {}
    for resource in state.get('resources', []):
        if resource.get('mode') != 'managed':
            continue
        address = (resource.get('module', '') + '.' if resource.get('module') else '') + resource['type'] + '.' + resource['name']
        for instance in resource.get('instances', []):
            if address in managed or instance.get('status') == 'tainted':
                raise ValueError('instancia duplicada ou tainted')
            managed[address] = instance.get('attributes', {}).get('id')
    if set(managed) != set(expected) or len(managed) != 6:
        raise ValueError('conjunto de instancias gerenciadas diferente das seis esperadas')
    for address, prefix in expected.items():
        actual = managed[address]
        if not isinstance(actual, str) or (not actual.lower().startswith(prefix.lower()) if address.endswith('operator_state') else actual.lower() != prefix.lower()):
            raise ValueError('ID de recurso inesperado: ' + address)
        if address.endswith('operator_state') and not re.fullmatch(r'[0-9a-fA-F-]{36}', actual[len(prefix):]):
            raise ValueError('ID da atribuicao RBAC invalido')
    outputs = state.get('outputs', {})
    if set(outputs) != expected_outputs:
        raise ValueError('outputs ausentes ou inesperados')
    values = {name: entry.get('value') for name, entry in outputs.items()}
    if (values['state_resource_group_name'] != state_rg or values['app_resource_group_name'] != app_rg or
        values['state_storage_account_name'] != storage or values['state_container_name'] != container or
        values['app_state_container_name'] != 'appstate' or values['bootstrap_state_key'] != key or
        values['app_service_state_key'] != 'app-service/' + key.split('/')[1]):
        raise ValueError('valores dos outputs nao correspondem ao backend esperado')
    return state, managed

try:
    local, local_ids = inspect(source)
    if destination:
        remote, remote_ids = inspect(destination)
        if remote['lineage'] != local['lineage'] or remote['serial'] < local['serial']:
            raise ValueError('lineage ou serial do remoto divergente')
        if remote_ids != local_ids or remote['outputs'] != local['outputs']:
            raise ValueError('IDs ou outputs do remoto divergentes do original')
except (OSError, UnicodeError, ValueError, KeyError, TypeError) as exc:
    print('MIGRAÇÃO INCOMPLETA: verificacao do state falhou (' + str(exc) + ').', file=sys.stderr)
    sys.exit(1)
PY
}

migrate_checked() {
  local source remote
  # mktemp cria nomes exclusivos, com permissoes restritas, ignorados pelo Git.
  # Ambas as copias ficam no disco para investigacao em caso de falha.
  umask 077
  source="$(mktemp "$ROOT/terraform.tfstate.pre-migration-XXXXXXXX.bak")"
  cp terraform.tfstate "$source"
  verify_migration_state "$source" || exit 1
  create_backend_files "$storage"
  if ! terraform init -migrate-state -backend-config=backend.hcl; then
    echo "MIGRAÇÃO INCOMPLETA: init/copia recusado ou falhou; preserve $source e investigue." >&2
    exit 1
  fi
  remote="$(mktemp "$ROOT/terraform.tfstate.remote-check-XXXXXXXX.bak")"
  if ! terraform state pull > "$remote"; then
    echo "MIGRAÇÃO INCOMPLETA: nao foi possivel ler o state remoto; preserve $source e $remote." >&2
    exit 1
  fi
  if ! verify_migration_state "$source" "$remote"; then
    echo "MIGRAÇÃO INCOMPLETA: remoto vazio/divergente; preserve $source e $remote; nao execute apply." >&2
    exit 1
  fi
  echo "State remoto conferido: seis instancias, IDs, lineage e outputs correspondem ao state original. Preserve $source e $remote."
}

if [[ "$MODE" == "--connect" ]]; then
  [[ ! -f terraform.tfstate && ! -f terraform.tfstate.backup && ! -f backend.tf && ! -f backend.hcl ]] || {
    echo "ERRO: state local ou backend encontrado. Nao reconecte sem investigar/migrar o state local." >&2; exit 1;
  }
  storage="$(find_storage)"
  exists="$(az storage blob exists --auth-mode login --account-name "$storage" --container-name "$container" --name "$key" --query exists -o tsv)"
  [[ "${exists,,}" == "true" ]] || { echo "ERRO: state remoto nao encontrado em $key." >&2; exit 1; }
  create_backend_files "$storage"
  terraform init -input=false -reconfigure -backend-config=backend.hcl
  umask 077
  check="$(mktemp "$ROOT/terraform.tfstate.remote-check-XXXXXXXX.bak")"
  if ! terraform state pull > "$check" || ! verify_migration_state "$check"; then
    echo "ERRO: state remoto incompleto/divergente; preserve $check e investigue." >&2
    exit 1
  fi
  echo "Conectado ao bootstrap state remoto completo, sem criar recursos. Preserve $check."
  exit 0
fi

if [[ "$MODE" == "--migrate" ]]; then
  require_complete_local_state
  storage="$(find_storage)"
  remote_state_absent "$storage"
  migrate_checked
  exit 0
fi

if [[ -f backend.tf ]]; then
  echo "ERRO: backend.tf existe: use --migrate se houver state local, ou --connect em clone limpo." >&2
  exit 1
fi

if [[ ! -f terraform.tfstate && -f terraform.tfstate.backup ]]; then
  echo "ERRO: backup de state local encontrado sem terraform.tfstate; investigue antes de planejar." >&2
  exit 1
fi
if [[ "$MODE" == "--apply" && -f terraform.tfstate ]]; then
  echo "ERRO: state local ja existe. Nao repita --apply inicial; reconcilie recursos/state e revise um plan de recuperacao separado." >&2
  exit 1
fi

if [[ ! -f terraform.tfstate && "$(az group exists --name "$state_rg")" == "true" ]]; then
  echo "ERRO: RG do state ja existe mas nenhum state local foi encontrado." >&2
  echo "Use --connect ou recupere o state anterior; nao importe/crie por cima sem revisao." >&2
  exit 1
fi
if [[ -f terraform.tfstate && "$(az group exists --name "$state_rg")" == "true" ]]; then
  storage="$(find_storage)"
  remote_state_absent "$storage"
fi

terraform init -input=false
terraform fmt -check -recursive
terraform validate
terraform plan -input=false -out=bootstrap.tfplan

if [[ "$MODE" == "--plan" ]]; then
  echo "Plan criado. Nenhuma alteracao aplicada."
  exit 0
fi

printf '\nATENCAO: isto criara recursos Azure e podera gerar custos.\n'
printf 'Subscription: %s\nState RG: %s\nApp RG: %s\n' "$TF_VAR_subscription_id" "$state_rg" "$app_rg"
printf 'Digite BOOTSTRAP para autorizar o Terraform Apply: '
read -r approval
[[ "$approval" == "BOOTSTRAP" ]] || { echo "Cancelado."; exit 1; }
terraform apply -input=false bootstrap.tfplan

require_complete_local_state
storage="$(terraform output -raw state_storage_account_name)"
# RBAC no data plane pode levar alguns minutos para propagar.
ready=0
for i in {1..18}; do
  if az storage blob list --auth-mode login --account-name "$storage" --container-name "$container" -o none 2>/dev/null; then
    ready=1
    break
  fi
  echo "Aguardando permissao Entra ID/RBAC de leitura do container (tentativa $i/18)..."
  sleep 10
done
if [[ "$ready" != 1 ]]; then
  echo "ERRO: sem acesso ao Blob Storage. STATE LOCAL PRESERVADO. Corrija RBAC e retome com o state atual." >&2
  exit 1
fi

remote_state_absent "$storage"
migrate_checked
echo "Bootstrap concluido e state migrado para Blob Storage. Preservar backups locais com seguranca."
echo "Backend da aplicacao: resource_group_name=$state_rg storage_account_name=$storage container_name=appstate key=app-service/${env}.tfstate"
