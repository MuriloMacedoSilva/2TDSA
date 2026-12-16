# CLYVO Vet — Bootstrap de infraestrutura Azure (Terraform)

## Finalidade e regra de execucao

**EXECUTAR SOMENTE UMA VEZ POR AMBIENTE, ANTES DE HABILITAR A PIPELINE DE APLICACAO.**

Este *bootstrap* provisiona via Terraform, sem `az group create` e sem `az storage account create`:

- Resource Group do estado, `rg-clyvo-tfstate-dev` por padrao;
- Storage Account `Standard_LRS` com nome deterministico e globalmente unico;
- containers Blob privados `tfstate` (bootstrap, configuração DevOps e RBAC do operador) e `appstate` (pipeline da API), versionamento e soft delete (30 dias);
- Resource Group de execucao da API, `rg-clyvo-dev` por padrao;
- papel `Storage Blob Data Contributor` ao operador na Storage Account para migrar o state e configurar o RBAC posterior;
- nenhuma permissao da pipeline nesta etapa: `infra/access` concede posteriormente acesso **apenas** a `appstate` e ao App Service no RG da aplicacao.

Os nomes, regiao, projeto e ambiente sao parametrizaveis (variaveis Terraform). Os dois Resource Groups ficam separados; a aplicacao continua gerenciada por `infra/app-service` com **outro Terraform state**.

> Observacao: "uma vez" e uma politica operacional. O Terraform e declarativo, e pode ser executado novamente por um operador autorizado para reparar falhas ou administrar mudancas de forma controlada. **Nunca apague o estado e rode novamente como se fosse a primeira instalacao.**

## Dependencias

- Terraform CLI >= 1.8 e Azure CLI autenticado (`az login`), no ambiente do operador;
- assinatura Azure ativa com permissoes para criar RG/Storage e **atribuir roles RBAC** (`Microsoft.Authorization/roleAssignments/write`);
- provedores `Microsoft.Storage`, `Microsoft.Resources`, `Microsoft.Authorization` e `Microsoft.Web` registrados pela administracao da subscription; os providers Terraform nao registram automaticamente;
- revisao de custo antes de `--apply` (Storage Standard_LRS gera custo de armazenamento e operacoes; os Resource Groups nao tem custo direto).

Nao execute o bootstrap pela pipeline principal: o backend remoto ainda nao existe neste primeiro passo. Nao ha necessidade de JDK, Java ou Azure DevOps configurados para este bootstrap.

## Uso inicial (um unico fluxo automatizado)

Na raiz desta pasta:

```bash
./scripts/bootstrap.sh --plan
./scripts/bootstrap.sh --apply
```

- `--plan`: valida HCL e gera plano para revisao; nao provisiona recursos.
- `--apply`: executa **somente apos confirmacao** `BOOTSTRAP`, provisiona com Terraform, verifica acesso Entra ID ao Blob e migra o **proprio estado do bootstrap** do backend local temporario para `bootstrap/dev.tfstate` no Azure Blob.
- O programa nao executa `az group create`, `az storage account create`, `az role assignment create`, deploy nem `terraform destroy`.
- `az` e usado apenas para autenticacao, verificacoes e leitura de metadados.

Para outro ambiente, forneca variaveis antes dos comandos:

```bash
export TF_VAR_environment=dev
export TF_VAR_project=clyvo
export TF_VAR_location=eastus2
```

O script recupera `TF_VAR_subscription_id` da conta selecionada no Azure CLI. `environment` aceita `dev`, `staging` ou `prod`; `project` tem de 2 a 8 caracteres alfanumericos minusculos. A Storage Account usa prefixo + hash da subscription com comprimento limitado a 24 caracteres. Confirme se os dois nomes de RG e a Storage Account estao livres e aprovados antes do apply: recursos anteriores nao sao importados nem assumidos como nossos.

## Por que o bootstrap comeca com state local?

O Azure Storage que hospedara o state **ainda nao existe**. Nao ha como inicializar um backend `azurerm` nele antes de cria-lo. A primeira execucao usa state local temporario, **depois migra** o state com `terraform init -migrate-state` para o container criado. O armazenamento remoto oferece criptografia em repouso e bloqueio de state. ([Microsoft](https://learn.microsoft.com/en-us/azure/terraform/terraform-backend), [HashiCorp](https://developer.hashicorp.com/terraform/language/backend/azurerm))

O script cria `backend.tf` e `backend.hcl` localmente, ignorados pelo Git. A configuracao usa `use_azuread_auth=true`, `use_cli=true` e nao armazena access keys. O Storage tem `shared_access_key_enabled=false`; os containers sao criados atraves do ARM via AzAPI, sem Shared Key. Antes de migrar, o script confirma acesso ao Blob e recusa sobrescrever um state remoto existente; `terraform init -migrate-state` pede confirmacao interativa (sem `-force-copy`). O executor da Azure DevOps usa Workload Identity Federation no container separado `appstate`.

No AzureRM 4.81.0, `features.storage.data_plane_available=false` impede que `azurerm_storage_account` aguarde o Blob Service pelo data plane usando Shared Key. Este modulo nao define `queue_properties` nem `static_website`, pre-condicao documentada para essa opcao; `blob_properties` e os containers AzAPI continuam gerenciados via ARM. O primeiro apply falhou na checagem de disponibilidade com `403 KeyBasedAuthenticationNotPermitted` apos criar a Storage Account, antes da atribuicao de `Storage Blob Data Contributor`. `storage_use_azuread=true` mudaria a autenticacao das APIs Blob/Queue, mas exigiria permissao de dados antes dessa atribuicao e nao resolveria esse ciclo de bootstrap; o backend remoto usa Entra ID independentemente do provider. Nao habilitar Shared Key para recuperar a execucao.

**Cuidado:** o `terraform.tfstate` local temporario e backups locais podem conter dados de infraestrutura. Proteja-os ate validar a migracao; nunca os versione ou apague no meio de uma falha. O programa interrompe antes da migracao caso falte acesso RBAC ao Blob.

## Recuperacao em outro clone

Depois que o state tiver sido migrado, num clone novo:

```bash
./scripts/bootstrap.sh --connect
```

Essa operacao apenas descobre a Storage Account existente pela tag, cria os arquivos locais de backend, conecta ao state remoto e confere o JSON contra as seis instancias e os IDs esperados. **Nao roda apply.** Ela recusa state/backend local preexistente e preserva uma copia protegida da leitura remota para auditoria. `terraform state list` sozinho pode retornar vazio com exit code zero e nao prova que o blob contem recursos.

Se o apply inicial teve falha, mantenha o `terraform.tfstate` original, resolva a falha e retome com cautela. Se o apply terminou mas a migracao foi interrompida **antes de criar `backend.tf`**, use `./scripts/bootstrap.sh --migrate` somente com as seis instancias ja registradas no state local original e apos verificar que nao ha state remoto concorrente. O comando nao aplica recursos e recusa substituir blob existente. Antes de criar o backend, guarda uma copia local unica `0600` ignorada pelo Git; depois do `init` le o remoto e compara seis instancias, IDs, lineage e outputs com a copia. Um `init` bem-sucedido sem copia, um blob vazio ou uma divergencia resultam em **MIGRAÇÃO INCOMPLETA** e interrupcao, sem apply e sem apagar backups. As copias de verificacao ficam preservadas. Se `backend.tf`/`backend.hcl` ja existir, houver migracao parcial ou blob remoto presente, interrompa e compare manualmente as copias antes de qualquer nova acao; nao rode `--connect` enquanto houver state local nao migrado.

### Migracao interrompida em dev em 2026-11-08: procedimento preparado, nao executado

Depois de responder `no` a confirmacao de copia de `terraform init -migrate-state`, o backend ficou configurado para `azurerm`, mas `terraform.tfstate` local passou a ter zero bytes. **O exit code do init e a listagem vazia nao comprovam a migracao.** `terraform.tfstate.backup` (25327 bytes, modo 0600) e o state completo, lineage `ac771679-ba47-4176-a351-9b34b58d4164`, serial 10, seis instancias gerenciadas, um data source, sete outputs e nenhum taint. `terraform.tfstate.recovery-20261108.bak` (12882 bytes, modo 0600) e anterior ao untaint: lineage igual, serial 4, tres instancias gerenciadas e uma Storage Account tainted. Preserve ambos, sem edicao.

O blob `tfstate/bootstrap/dev.tfstate` em `stclyvodev114b2fc3` **nao contem os seis recursos**: JSON Terraform valido de 181 bytes, lineage `5d910668-4a20-91a0-6847-7a28eb509efa`, serial 1, zero recursos e zero outputs; ETag `0x8DF3DA23BD51E0D`, modificado em `2026-11-08T14:11:50Z`, lease `available/unlocked`. Foram encontradas seis versoes: duas de zero bytes e quatro de 181 bytes com o mesmo state vazio; nenhuma versao completa nem snapshot foi encontrado. Os seis IDs do backup completo foram consultados por leitura no Azure e correspondem aos recursos existentes. Este inventario e pontual: confirme novamente ausencia de escritores, versoes, ETag e identidades antes de qualquer operacao futura.

**Recuperacao efetiva exige autorizacao especifica e esta BLOQUEADA pelo lineage diferente.** A [documentacao oficial de `terraform state push`](https://developer.hashicorp.com/terraform/cli/commands/state/push) diz que o comando normal rejeita lineage diferente (e rejeita serial remoto maior). Nao use `-force`, nao edite o JSON e nao apague o blob para contornar a verificacao. `--migrate` tambem nao se aplica: o backend ja esta configurado e o blob existe.

Procedimento para uma janela futura de recuperacao controlada:

1. Suspender outros escritores; conferir subscription, identidade, backend/conta/key, backups `0600` e SHA-256, ausencia de processos e locks, inventario Azure por ID e metadados/versoes do blob. Se o remoto mudou ou contiver recursos, parar. Preservar o blob atual **integralmente** em copia local protegida e confirmar seu hash, ETag e version ID, sem remover versoes/snapshots; conservar tambem os dois backups locais.
2. Revisar com o responsavel pelo state o conflito de lineage e obter autorizacao explicita para uma estrategia suportada de substituicao do state vazio sob controle de concorrencia. Avaliar a documentacao de migracao do backend Terraform com origem local isolada e destino existente: pode requerer confirmacao de substituicao; nao prosseguir se houver escrita nao explicada ou se a ferramenta exigir ignorar as verificacoes sem aprovacao formal. Se a estrategia normal nao puder reconciliar lineage, interromper para decisao de recuperacao com suporte especializado; nao tentar `state push -force`, renomear lineage ou deletar blob.
3. Na estrategia aprovada, manter copia completa do remoto e das versoes, obter lock exclusivo gerenciado pelo Terraform, reconferir ETag imediatamente antes de escrever e rejeitar mudanca concorrente. Nao confiar apenas no lock se outro cliente puder escrever diretamente no Blob. Somente executar a operacao de restauracao aprovada, sem `apply`, `destroy`, `rm`, `mv` ou `import`.
4. Ler o state remoto apos a escrita com seguranca, confirmar lineage original, seis instancias gerenciadas, um data source, sete outputs e igualdade dos seis IDs com o backup e com Azure; confirmar serial/ETag/versao novos, preservar evidencias e apenas depois considerar um `plan` read-only para revisao de drift. Nao executar plan/apply contra o remoto vazio.

### Execucao parcial de dev: reconciliar antes de retomar

O apply inicial de dev criou `rg-clyvo-tfstate-dev`, `rg-clyvo-dev` e `stclyvodev114b2fc3`, todos presentes no state local. Os containers e a atribuicao RBAC nao foram criados, e `tfstate/bootstrap/dev.tfstate` nao existe. Verifique novamente o inventario Azure e `terraform state list` antes de qualquer operacao posterior; se algum recurso existir fora do state, interrompa para revisar a importacao pelo ID exato, sem recriar nem sobrescrever. **Nao rode `--apply` novamente como bootstrap inicial:** o script recusa state local existente. `--plan` tambem pode falhar antes do plan enquanto o container `tfstate` nao existir, porque sua verificacao de blob exige acesso ao data plane; nao interprete isso como ausencia de state.

Um plan diagnostico com o state local original confirmou que a Storage Account ficou **tainted** apos o erro 403: o Terraform proporia `-/+`, bloqueado por `prevent_destroy`. Ela ja esta no state e existe na Azure; **nao importar nem remover a protecao**. A correcao do provider, sozinha, nao remove o taint. Em uma etapa futura com autorizacao especifica, proteger uma copia do state local, reconfirmar a conta/ID no Azure, executar `terraform untaint 'module.state_storage.azurerm_storage_account.state'` no backend local e revisar `TF_VAR_subscription_id=<SUBSCRIPTION_ID> terraform plan -input=false -out=bootstrap-recovery.tfplan`. Se o plan ainda propuser delete/substituicao, parar. Aplicar somente o plan de recuperacao aprovado, sem repetir `--apply` inicial; confirmar as seis instancias no state, as configuracoes de seguranca e acesso ao Blob antes de `--migrate`. Se a migracao falhar ou o blob ja existir, preserve state e backups, compare ambos manualmente e nao use `--connect` enquanto houver state local pendente.

## Integracao com infra/app-service

O backend da aplicacao deve usar:

- `resource_group_name`: output `state_resource_group_name`;
- `storage_account_name`: output `state_storage_account_name`;
- `container_name`: output `app_state_container_name` (`appstate`);
- `key`: `app-service/dev.tfstate` (ambiente parametrizado);
- `use_azuread_auth`: `true`;
- `use_oidc`: `true` para Azure DevOps WIF, conforme o task/Service Connection;
- sem credenciais hardcoded e sem acesso de pipeline ao container `tfstate` do bootstrap.

**O Terraform da aplicacao deve referenciar `rg-clyvo-dev` existente como data source**, como ja foi projetado. Ele nao pode recriar os Resource Groups do bootstrap.

A Service Connection Azure DevOps **nao e criada pelo modulo de bootstrap**. Ela e a identidade/federacao sao criadas pelo Terraform em [`infra/devops`](../devops/README.md), com state `tfstate/devops/<ambiente>.tfstate` e credenciais iniciais do operador. Depois use `infra/access` para vincular o **principal object ID** ao container `appstate` e conceder Reader, Website Contributor e Web Plan Contributor no RG da aplicacao. Nunca conceder RBAC da pipeline no container `tfstate` ou no RG de state.

A pipeline de aplicacao deve produzir `terraform plan` e exigir aprovacao explicita para `apply` e para deploy. Nunca aprovar destruicoes ou substituicoes de Storage de state.

## Seguranca e limites

- `prevent_destroy` nos dois Resource Groups, Storage Account e containers; protecao nao substitui controle de acesso.
- Container privado, sem acesso publico a blobs, TLS >=1.2, Shared Key desabilitado.
- Storage acessivel por endpoint publico para compatibilidade com agente MS-hosted, **mas autenticado por Entra ID**; para ambiente mais restrito, usar agentes privados e firewall/Private Endpoint.
- Mesmo com soft delete e versoes, mantenha estrategia de backup e controles de acesso ao state.
- Para validacao offline, instalar Terraform e rodar `terraform fmt -check -recursive`, `terraform init -backend=false -input=false` e `terraform validate`. `init` baixa providers; `validate` nao faz chamadas Azure. O script executa essas verificacoes antes do plan; `--plan` **consulta Azure** e nao e validacao offline.
- A unica conta com acesso a todos os states e o operador do bootstrap; restrinja e monitore essa conta. Nao executar o script ACI `azure/scripts/99-destroy.sh` contra nenhum dos RGs deste fluxo.
