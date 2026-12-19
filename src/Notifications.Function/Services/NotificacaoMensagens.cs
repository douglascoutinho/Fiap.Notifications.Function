using Fiap.Notifications.Function.Models;

namespace Fiap.Notifications.Function.Services;

/// <summary>
/// Texto das notificações (o envio de e-mail continua simulado, registrado em log),
/// igual ao que a NotificationsAPI escrevia no console.
/// </summary>
public static class NotificacaoMensagens
{
    public static string PagamentoProcessado(EventResult<ProcessarPagamentoEvent> result)
    {
        if (result.Data?.StatusPagamento == StatusPagamentoEnum.Aprovado)
        {
            return $"Pagamento Aprovado: Email de confirmação foi enviado para o endereco: {result.Data.Email} - {result.Key}";
        }

        return "Pagamento Reprovado";
    }

    public static string UsuarioCriado(EventResult<ProcessoCriacaoUsuarioEvent> result)
    {
        return $"Email de boas vindas enviado. Email: {result.Data?.Email} - Nome: {result.Data?.Nome} - {result.Key}";
    }
}
