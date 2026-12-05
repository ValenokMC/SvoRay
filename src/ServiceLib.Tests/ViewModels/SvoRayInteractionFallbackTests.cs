using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Extensions;
using ReactiveUI.Primitives.Signals;

namespace ServiceLib.Tests.ViewModels;

// Inside the namespace: this scope is searched first, so Should() binds to AwesomeAssertions, not to TUnit's global Should().
using AwesomeAssertions;

/// <summary>
/// The shell registers a no-op fallback for ProfilesViewModel.DispatcherRefreshServersBizInteraction
/// (v2rayN's profiles view is not shown in SvoRay). It must stop the unhandled-interaction error and
/// must run only after the handlers of a real view, which are registered later.
/// </summary>
public class SvoRayInteractionFallbackTests
{
    [Test]
    public async Task WithoutAnyHandler_TheInteractionIsUnhandled()
    {
        var interaction = new Interaction<RxVoid, RxVoid>();

        var act = async () => await interaction.Handle(RxVoid.Default);

        await act.Should().ThrowAsync<UnhandledInteractionException<RxVoid, RxVoid>>();
    }

    [Test]
    public async Task AFallbackRegisteredFirst_ShouldHandleItAndStayBehindAViewsHandler()
    {
        var interaction = new Interaction<RxVoid, RxVoid>();
        var fallbackCalls = 0;
        var viewCalls = 0;
        using var fallback = interaction.RegisterHandler(context =>
        {
            fallbackCalls++;
            context.SetOutput(RxVoid.Default);
        });

        await interaction.Handle(RxVoid.Default);
        fallbackCalls.Should().Be(1);

        using var view = interaction.RegisterHandler(context =>
        {
            viewCalls++;
            context.SetOutput(RxVoid.Default);
        });
        await interaction.Handle(RxVoid.Default);

        viewCalls.Should().Be(1);
        fallbackCalls.Should().Be(1);
    }
}
