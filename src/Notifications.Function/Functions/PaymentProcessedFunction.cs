using System.Text.Json;
using Fiap.Notifications.Function.Models;
using Fiap.Notifications.Function.Services;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Fiap.Notifications.Function.Functions;

/// <summary>Substitui o ConsumerPaymentProcessedEventService (fila "notificacao-payment-processed-event").</summary>
public class PaymentProcessedFunction(ILogger<PaymentProcessedFunction> logger)
{
    public const string QueueName = "notificacao-payment-processed-event";

    [Function(nameof(PaymentProcessedFunction))]
    public void Run([QueueTrigger(QueueName, Connection = "AzureWebJobsStorage")] string message)
    {
        var evento = JsonSerializer.Deserialize<EventResult<ProcessarPagamentoEvent>>(message, JsonDefaults.Options)
            ?? throw new InvalidOperationException($"Mensagem inválida na fila '{QueueName}'.");

        logger.LogInformation("Mensagem recebida: {Event} - {Key}", evento.Event, evento.Key);
        logger.LogInformation("{Mensagem}", NotificacaoMensagens.PagamentoProcessado(evento));
    }
}
