using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Fiap.Notifications.Function.Functions;

/// <summary>Substitui o ConsumerDefaultEventService (fila "notifications-default").</summary>
public class DefaultNotificationFunction(ILogger<DefaultNotificationFunction> logger)
{
    public const string QueueName = "notifications-default";

    [Function(nameof(DefaultNotificationFunction))]
    public void Run([QueueTrigger(QueueName, Connection = "AzureWebJobsStorage")] string message)
    {
        // O produtor original serializava a mensagem como uma string JSON ("texto").
        // Se vier texto puro, usa o conteúdo como está.
        string? texto;
        try
        {
            texto = JsonSerializer.Deserialize<string>(message);
        }
        catch (JsonException)
        {
            texto = message;
        }

        logger.LogInformation("Mensagem recebida: {Queue}", QueueName);
        logger.LogInformation("{Mensagem}", texto);
    }
}
