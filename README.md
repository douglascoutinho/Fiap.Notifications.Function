# Fiap.Notifications.Function

Migração do microsserviço **Fiap.Notifications (NotificationsAPI)** para **Azure Functions** (serverless).
Os três consumidores RabbitMQ que rodavam continuamente no container (`BackgroundService`)
viraram funções acionadas (*trigger*) por mensagens em filas do **Azure Storage Queue**.
Quando não há mensagens, nada está executando (escala para zero).

## De → Para

| NotificationsAPI (antes) | Fila | Azure Function (agora) |
|---|---|---|
| `ConsumerUserCreatedEventService` | `user-created-event` | `UserCreatedFunction` |
| `ConsumerPaymentProcessedEventService` (fila ligada à exchange `payment-processed-exchange`) | `notificacao-payment-processed-event` | `PaymentProcessedFunction` |
| `ConsumerDefaultEventService` | `notifications-default` | `DefaultNotificationFunction` |
| `NotificarController` (`POST /api/Notificar`, publicava em `notifications-default`) | — | `NotificarFunction` (`POST /api/notificar`, grava em `notifications-default`) |

Os nomes das filas foram mantidos, e o formato das mensagens também (`EventResult<T>` em JSON),
então os produtores só precisam trocar **onde** publicam (ver "Ajuste nos produtores").
O envio de e-mail continua simulado: o texto da notificação é registrado em log (Application Insights).

## Estrutura

```
infra/main.bicep                    Infraestrutura como código (Bicep)
src/Notifications.Function/         Código das funções (.NET 10, isolated worker)
  Functions/                        As quatro funções
  Models/                           Eventos (EventResult, pagamento, usuário)
  Services/                         Textos das notificações e opções de JSON
```

## Recursos criados pelo Bicep

| Recurso | Detalhe |
|---|---|
| Function App | Plano de Consumo (Windows, `Y1`), .NET 10 isolated |
| Storage Account | Standard LRS, com as 3 filas acima |
| Application Insights + Log Analytics | Logs e telemetria |

## Por que Azure Storage Queue e não RabbitMQ?

O gatilho de RabbitMQ do Azure Functions só tem suporte completo nos planos Premium e Dedicado
(App Service), que têm custo fixo mensal. Os planos de consumo (os únicos com escala a zero e
cota gratuita) não suportam esse gatilho. Além disso, um RabbitMQ rodando local ou em cluster
local não é alcançável por uma função hospedada no Azure. Por isso, o fluxo de notificações
passou a usar filas do Azure Storage como mensageria das funções.

## Deploy

Pré-requisitos: Azure CLI, Azure Functions Core Tools v4 e .NET 10 SDK.

Valores deste projeto:

| Recurso | Nome |
|---|---|
| Grupo de recursos | `Fiap-func` |
| Região | `westus2` |
| Function App | `function-notifications-tlwbjf` |
| Conta de armazenamento | `stnotiftlwbjf` |

Os nomes do Function App e da conta de armazenamento são gerados pelo Bicep (veja as saídas `functionAppName` e o nome da conta no resultado do deploy). Comandos em PowerShell, na ordem de execução:

```powershell
# 0. Ferramentas
az --version
func --version
dotnet --version

# 1. Login e assinatura
az login
az account list --output table
az account set --subscription "<NOME_OU_ID_DA_ASSINATURA>"
az account show --output table

# 2. Grupo de recursos (crie só se não existir)
az group show --name Fiap-func --output table
az group create --name Fiap-func --location westus2

# 3. Infraestrutura (Function App, plano de consumo, storage e Application Insights)
az deployment group create -g Fiap-func -f infra/main.bicep
az resource list --resource-group Fiap-func --output table

# 4. Código das funções (use o nome retornado em "functionAppName")
cd src/Notifications.Function
dotnet build -c Release
func azure functionapp publish function-notifications-tlwbjf

# 5. Conferir
az functionapp function list --name function-notifications-tlwbjf --resource-group Fiap-func --output table
az functionapp show --name function-notifications-tlwbjf --resource-group Fiap-func --query "{estado:state, host:defaultHostName}" --output table
```

Se a Function App estiver parada: `az functionapp start --name function-notifications-tlwbjf --resource-group Fiap-func` (ou `restart`).

Antes de publicar, confira dois pontos:

- O `host.json` precisa ter `"messageEncoding": "none"` nas extensões de fila (as APIs enviam JSON em texto puro, sem Base64). Sem isso, a Function não consegue ler as mensagens.
- A Function, a API de usuários, a de catálogo e a de pagamentos precisam usar a **mesma conta de armazenamento**. Veja os nomes das configurações da Function (sem os valores):

```powershell
az functionapp config appsettings list --name function-notifications-tlwbjf --resource-group Fiap-func --query "[].name" --output tsv

# Para definir uma configuração (não coloque segredos em arquivos versionados)
az functionapp config appsettings set --name function-notifications-tlwbjf --resource-group Fiap-func --settings "NOME=VALOR"
```

## Executar localmente

```bash
# terminal 1: emulador de storage (filas)
npx azurite --silent --location .azurite

# terminal 2
cd src/Notifications.Function
cp local.settings.json.example local.settings.json
func start
```

## Testar

As mensagens são **texto JSON puro** (`messageEncoding: none` no `host.json`).

```bash
# usuário criado
az storage message put --queue-name user-created-event \
  --connection-string "<connection-string>" \
  --content '{"Key":"11111111-1111-1111-1111-111111111111","Event":"UserCreated","Data":{"Nome":"Maria","Email":"maria@exemplo.com"}}'

# pagamento aprovado (StatusPagamento: 1 = Aprovado, 2 = Reprovado)
az storage message put --queue-name notificacao-payment-processed-event \
  --connection-string "<connection-string>" \
  --content '{"Key":"22222222-2222-2222-2222-222222222222","Event":"PaymentProcessed","Data":{"IdUsuario":1,"Nome":"Maria","Email":"maria@exemplo.com","IdJogo":10,"Preco":59.9,"StatusPagamento":1}}'
```

Localmente use `UseDevelopmentStorage=true` como connection string. No Azure, o resultado
aparece em *Function App → Monitor → Logs* ou no Application Insights.

Endpoint HTTP (precisa da chave da função, `x-functions-key`):

```bash
curl -X POST "https://<functionAppName>.azurewebsites.net/api/notificar" \
  -H "x-functions-key: <chave>" -H "Content-Type: application/json" \
  -d '"Olá, notificação de teste"'
```

## Operação: filas, logs e teste do fluxo completo

### Conferir as filas

Os comandos usam o login do Azure (`--auth-mode login`), que exige o papel *Storage Queue Data Contributor* na conta de armazenamento. Se der "permission denied", use `--connection-string` como na seção *Testar*.

```powershell
# Listar as filas
az storage queue list --account-name stnotiftlwbjf --auth-mode login --query "[].name" --output tsv

# Ver (sem remover) as mensagens da fila de pagamentos e da fila de erro
az storage message peek --queue-name notificacao-payment-processed-event --account-name stnotiftlwbjf --auth-mode login --num-messages 10
az storage message peek --queue-name notificacao-payment-processed-event-poison --account-name stnotiftlwbjf --auth-mode login --num-messages 10

# Limpar uma fila (apaga todas as mensagens)
az storage message clear --queue-name notificacao-payment-processed-event --account-name stnotiftlwbjf --auth-mode login
```

### Acompanhar o log (abra em um terminal e deixe rodando)

```powershell
az functionapp log tail --name function-notifications-tlwbjf --resource-group Fiap-func
```

No portal: Function App → **Log stream** (ao vivo), **Invocations** (cada execução) ou **Logs** (Application Insights), por exemplo `traces | order by timestamp desc | take 50`.

### Teste isolado da Function (sem as APIs)

```powershell
$msg = '{"Key":"3f2b8f0e-1c1a-4c1e-9d55-0a7c3c1d9a11","Event":"PaymentProcessedEvent","Data":{"IdUsuario":1,"Nome":"Teste","Email":"<SEU_EMAIL>","IdJogo":1,"Preco":99.9,"StatusPagamento":1}}'

az storage message put --queue-name notificacao-payment-processed-event --account-name stnotiftlwbjf --auth-mode login --content $msg
```

Em poucos segundos: uma nova invocação no log, a fila vazia, e o texto da notificação registrado no log (o envio de e-mail é simulado).

### Teste do fluxo completo (APIs + Function)

```powershell
# Terminal 1: acesso ao catálogo
kubectl port-forward svc/catalog-api 8092:8092

# Terminais 2 e 3: logs das APIs
kubectl logs deploy/payments-api-deployment -f --since=1m
kubectl logs deploy/catalog-api-deployment -f --since=1m | Select-String "Mensagem recebida|Falha|Exception|fila"
```

No Swagger do catálogo (http://127.0.0.1:8092/swagger), faça **Authorize** com `Bearer <token da API de usuários>` e envie `POST /api/Biblioteca` com `{ "id_Jogo": 1, "preco": 99.9, "email": "<SEU_EMAIL>" }`. Sequência esperada:

1. O catálogo publica em `queue-order-placed`.
2. Pagamentos: `Pedido recebido: OrderPlacedEvent ...`.
3. Pagamentos publica em `catalogo-payment-processed-event` e `notificacao-payment-processed-event`.
4. Catálogo: `Mensagem recebida: PaymentProcessedEvent ... Status: Aprovado`.
5. A Function registra uma nova invocação com a notificação.

O simulador reprova 20% dos pagamentos. Se cair em "Reprovado", repita o pedido.

### Problemas comuns

| Sintoma | Causa provável |
|---|---|
| A fila da Function acumula mensagens e nada acontece | Function parada, em outra conta de armazenamento, ou `host.json` sem `"messageEncoding": "none"` |
| Mensagem foi para a fila `-poison` | A Function falhou 5 vezes: veja o erro no log, corrija e reenvie a mensagem para a fila principal |
| A fila fica vazia e não há invocação | As APIs não estão publicando: confira o log de pagamentos e o campo `azureStorageConta` em `GET /api/Ambiente/Variavel-Secret-V2` de cada API |

### Segurança: rotacionar a chave da conta de armazenamento

```powershell
az storage account keys renew --account-name stnotiftlwbjf --resource-group Fiap-func --key key1

# Recriar o Secret das APIs com a connection string nova (copie-a no portal antes)
$cs = (Get-Clipboard -Raw).Trim()
kubectl delete secret azure-storage-credentials --ignore-not-found
kubectl create secret generic azure-storage-credentials --from-literal=connection-string="$cs"
Remove-Variable cs
kubectl rollout restart deployment/users-api-deployment
kubectl rollout restart deployment/catalog-api-deployment
kubectl rollout restart deployment/payments-api-deployment
```

Atualize também a configuração de conexão da Function com a chave nova. Para apagar **todos** os recursos no fim do trabalho (inclui a conta de armazenamento e as filas): `az group delete --name Fiap-func --yes --no-wait`.

## Produtores (Users API, Catalog API e Payments API)

Os produtores já foram migrados do RabbitMQ para o Azure Storage Queue (pacote `Azure.Storage.Queues`, mensagem em JSON de texto puro, sem Base64). Cada um grava na fila com o mesmo nome que a Function lê:

| Produtor | Publica em | Consumidor |
|---|---|---|
| Users API | `user-created-event` | `UserCreatedFunction` |
| Payments API | `notificacao-payment-processed-event` e `catalogo-payment-processed-event` | `PaymentProcessedFunction` e a API de catálogo |
| Catalog API | `queue-order-placed` | API de pagamentos |

- A exchange fanout `payment-processed-exchange` do RabbitMQ não existe no Storage Queue. Por isso a API de pagamentos publica a mesma mensagem nas duas filas de resultado, uma para cada consumidor.
- A connection string da conta de armazenamento fica em segredo (Secret `azure-storage-credentials` no Kubernetes, user-secrets localmente), nunca no repositório.
- Todas as APIs precisam usar a mesma conta de armazenamento da Function.

Exemplo de publicação, usado nas APIs:

```csharp
using Azure.Storage.Queues;
using System.Text.Json;

public class QueuePublishService(IConfiguration configuration)
{
    public async Task SendMessageAsync<T>(string targetQueue, T messageObject)
    {
        var queue = new QueueClient(configuration["AzureStorage:ConnectionString"], targetQueue);
        await queue.CreateIfNotExistsAsync();
        await queue.SendMessageAsync(JsonSerializer.Serialize(messageObject)); // texto puro, sem Base64
    }
}
```

## Tratamento de falhas

Se uma função lançar exceção (por exemplo, JSON inválido), a mensagem volta para a fila e é
tentada de novo. Depois de 5 tentativas (`maxDequeueCount`), vai para a fila `<nome>-poison`.
No RabbitMQ original (`autoAck: true`) a mensagem era descartada em caso de falha.

## Desativar o container antigo

Depois de validar as funções:

```bash
kubectl delete deploy notifications-api-deployment
kubectl delete deploy rabbitmq   # só se nenhum outro serviço usar o RabbitMQ (as APIs de usuários, catálogo e pagamentos já usam as filas do Azure)
```

## Custos

Plano de Consumo: cobrança por execução, com cota gratuita mensal por assinatura. Não há
instância fixa ligada. A conta de armazenamento é cobrada à parte (centavos).
