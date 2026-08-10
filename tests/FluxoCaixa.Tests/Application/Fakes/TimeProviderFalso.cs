namespace FluxoCaixa.Tests.Application.Fakes;

/// <summary>
/// TimeProvider com relógio controlável manualmente, para tornar determinísticos os testes
/// de regras dependentes do tempo (sem depender do relógio real do sistema).
/// </summary>
public sealed class TimeProviderFalso(DateTimeOffset agora) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => agora;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
