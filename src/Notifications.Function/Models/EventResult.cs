namespace Fiap.Notifications.Function.Models;

/// <summary>Envelope dos eventos publicados pelos outros microsserviços.</summary>
public class EventResult
{
    /// <summary>Identificador do evento.</summary>
    public Guid Key { get; set; }

    /// <summary>Nome do evento.</summary>
    public string? Event { get; set; }
}

/// <summary>Envelope com os dados do evento.</summary>
public class EventResult<T> : EventResult
{
    public T? Data { get; set; }
}
