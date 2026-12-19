using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fiap.Notifications.Function.Services;

public static class JsonDefaults
{
    // Case-insensitive (aceita "Data" e "data") e enum tanto como número (1) quanto como texto ("Aprovado"),
    // já que os produtores serializam com System.Text.Json padrão.
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
}
