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

```bash
az login

# 1. Infraestrutura (use o grupo de recursos existente)
az deployment group create -g Fiap -f infra/main.bicep

# 2. Código das funções (use o nome retornado em "functionAppName")
cd src/Notifications.Function
func azure functionapp publish <functionAppName>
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

## Ajuste nos produtores (Users API, Payments API e demais)

Quem publicava no RabbitMQ passa a gravar na fila do Azure. Pacote: `Azure.Storage.Queues`.
Troque a implementação de `PublishService`, mantendo os mesmos nomes de fila:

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

- **Users API:** publicar em `user-created-event`.
- **Payments API:** a exchange fanout `payment-processed-exchange` não existe no Storage Queue;
  publique direto em `notificacao-payment-processed-event`. Se outro serviço também consumia essa
  exchange, ele precisa de uma fila própria e o produtor deve enviar a mensagem para cada uma.
- A connection string da conta de armazenamento fica em segredo (Secret do Kubernetes, user-secrets), nunca no repositório.

## Tratamento de falhas

Se uma função lançar exceção (por exemplo, JSON inválido), a mensagem volta para a fila e é
tentada de novo. Depois de 5 tentativas (`maxDequeueCount`), vai para a fila `<nome>-poison`.
No RabbitMQ original (`autoAck: true`) a mensagem era descartada em caso de falha.

## Desativar o container antigo

Depois de validar as funções:

```bash
kubectl delete deploy notifications-api-deployment
```

## Custos

Plano de Consumo: cobrança por execução, com cota gratuita mensal por assinatura. Não há
instância fixa ligada. A conta de armazenamento é cobrada à parte (centavos).
