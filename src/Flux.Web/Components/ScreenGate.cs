namespace Flux.Web.Components;

/// <summary>Один запрос к базе на сеанс экрана. Страницы делят его при переключении.</summary>
public sealed class ScreenGate
{
    public SemaphoreSlim Gate { get; } = new(1, 1);
}
