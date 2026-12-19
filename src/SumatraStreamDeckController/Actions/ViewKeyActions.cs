using BarRaider.SdTools;
using SumatraStreamDeckController.Dde;
using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Actions;

/// <summary>
/// A key that switches SumatraPDF to one page layout. It is greyed out while another layout is active, or while
/// SumatraPDF has no document open. SumatraPDF before 3.7 can't report the layout, so there every layout key shows its
/// normal image, rather than all looking disabled.
/// </summary>
public abstract class LayoutKeyAction : SumatraKeyAction
{
    /// <summary>The grey image (state 0 in manifest.json).</summary>
    internal const uint GreyedOutImage = 0;

    /// <summary>The normal image (state 1).</summary>
    internal const uint NormalImage = 1;

    private readonly IDisposable _subscription;

    protected LayoutKeyAction(ISDConnection connection, InitialPayload payload)
        : this(connection, payload, SumatraDdeClient.Instance, SumatraStatePoller.Instance)
    {
    }

    private protected LayoutKeyAction(ISDConnection connection, InitialPayload payload, ISumatraClient client, ISumatraStateSource states)
        : base(connection, payload, client)
    {
        ShownValue<uint> shownState = new(state => Connection.SetStateAsync(state), $"{GetType().Name}: SetState");
        _subscription = states.Subscribe(state => shownState.ShowAsync(ImageStateFor(state, Layout)));
    }

    /// <summary>The layout this key switches to.</summary>
    protected abstract SumatraLayout Layout { get; }

    /// <summary>The image a key for <paramref name="layout"/> shows in <paramref name="state"/>.</summary>
    internal static uint ImageStateFor(SumatraState state, SumatraLayout layout) => state switch
    {
        _ when state == SumatraState.None => GreyedOutImage,
        // A document is open but its layout is unknown, because SumatraPDF is older than 3.7.
        { Layout: null } => NormalImage,
        _ => state.Layout == layout ? NormalImage : GreyedOutImage,
    };

    public override void Dispose() => _subscription.Dispose();
}
