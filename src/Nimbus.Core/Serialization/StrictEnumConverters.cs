using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nimbus.Core.Serialization;

/// <summary>열거형을 이름 문자열(PascalCase 그대로)로만 읽고 쓴다. 숫자 값과 알 수 없는 이름은 거부한다.</summary>
public sealed class StrictEnumConverter<TEnum> : JsonStringEnumConverter<TEnum>
    where TEnum : struct, Enum
{
    public StrictEnumConverter() : base(null, false)
    {
    }
}

/// <summary>열거형을 camelCase 이름 문자열로만 읽고 쓴다. 숫자 값과 알 수 없는 이름은 거부한다.</summary>
public sealed class StrictCamelCaseEnumConverter<TEnum> : JsonStringEnumConverter<TEnum>
    where TEnum : struct, Enum
{
    public StrictCamelCaseEnumConverter() : base(JsonNamingPolicy.CamelCase, false)
    {
    }
}
