using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;

namespace Fiap.Notifications.Function.Functions;

/// <summary>
/// Substitui o NotificarController (POST /api/Notificar): recebe uma mensagem (string JSON)
/// e a coloca na fila "notifications-default", que dispara a DefaultNotificationFunction.
/// Autenticação por chave da função (header x-functions-key) no lugar do JWT da API original.
/// </summary>
public class NotificarFunction
{
  [Function(nameof(NotificarFunction))]
  public async Task<NotificarResponse> Run(
      [HttpTrigger(AuthorizationLevel.Function, "post", Route = "notificar")] HttpRequestData req)
  {
    string? mensagem = null;
    try
    {
      mensagem = await req.ReadFromJsonAsync<string>();
    }
    catch (Exception ex) when (ex is JsonException or AggregateException)
    {
      // corpo inválido (JSON malformado ou encoding errado): tratado abaixo como mensagem vazia
    }

    if (string.IsNullOrWhiteSpace(mensagem))
    {
      var erro = req.CreateResponse(HttpStatusCode.BadRequest);
      await erro.WriteStringAsync("Campo menssagem é obrigatório.");
      return new NotificarResponse { HttpResponse = erro };
    }

    var ok = req.CreateResponse(HttpStatusCode.OK);
    await ok.WriteStringAsync("Solicitação Enviada Com Sucesso.");

    return new NotificarResponse
    {
      // mesmo formato do PublishService original: a mensagem serializada como string JSON
      Mensagem = JsonSerializer.Serialize(mensagem),
      HttpResponse = ok
    };
  }
}

public class NotificarResponse
{
  [QueueOutput(DefaultNotificationFunction.QueueName, Connection = "AzureWebJobsStorage")]
  public string? Mensagem { get; set; }

  [HttpResult]
  public HttpResponseData HttpResponse { get; set; } = default!;
}