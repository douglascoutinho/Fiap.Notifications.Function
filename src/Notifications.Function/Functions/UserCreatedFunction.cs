using System.Text.Json;
using Fiap.Notifications.Function.Models;
using Fiap.Notifications.Function.Services;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Fiap.Notifications.Function.Functions;

/// <summary>Substitui o ConsumerUserCreatedEventService (fila "user-created-event").</summary>
public class UserCreatedFunction(ILogger<UserCreatedFunction> logger)
{
    public const string QueueName = "user-created-event";

    [Function(nameof(UserCreatedFunction))]
    public void Run([QueueTrigger(QueueName, Connection = "AzureWebJobsStorage")] string message)
    {
        var evento = JsonSerializer.Deserialize<EventResult<ProcessoCriacaoUsuarioEvent>>(message, JsonDefaults.Options)
            ?? throw new InvalidOperationException($"Mensagem inválida na fila '{QueueName}'.");

        logger.LogInformation("Mensagem recebida: {Event} - {Key}", evento.Event, evento.Key);
        logger.LogInformation("{Mensagem}", NotificacaoMensagens.UsuarioCriado(evento));
    }
}
