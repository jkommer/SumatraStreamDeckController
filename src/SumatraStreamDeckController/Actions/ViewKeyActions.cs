using BarRaider.SdTools;

namespace SumatraStreamDeckController.Actions;

/// <summary>
/// A key that switches SumatraPDF to one page layout. It is greyed out while another layout is active, or while
/// SumatraPDF has no document open. SumatraPDF before 3.7 can't report the layout, so there every view key shows its
/// normal image, rather than all looking disabled.
/// </summary>
public abstract class ViewKeyAction : SumatraKeyAction
{
    /// <summary>The grey image (state 0 in manifest.json).</summary>
    internal const uint OffState = 0;

    /// <summary>The normal image (state 1).</summary>
    internal const uint OnState = 1;

    private readonly ShownValue<uint> _shownState;
    private readonly IDisposable _subscription;

    protected ViewKeyAction(ISDConnection connection, InitialPayload payload)
        : this(connection, payload, SumatraDdeClient.Instance, SumatraStatePoller.Instance)
    {
    }

    /// <summary>
    /// For tests: as the other constructor, but sending to <paramref name="client"/> and showing the state from
    /// <paramref name="states"/> instead of the shared <see cref="SumatraDdeClient.Instance"/> and <see cref="SumatraStatePoller.Instance"/>.
    /// </summary>
    private protected ViewKeyAction(ISDConnection connection, InitialPayload payload, ISumatraClient client, ISumatraStateSource states)
        : base(connection, payload, client)
    {
        _shownState = new(state => Connection.SetStateAsync(state), $"{GetType().Name}: SetState");
        _subscription = states.Subscribe(state => _shownState.ShowAsync(ImageStateFor(state, Layout)));
    }

    /// <summary>The layout this key switches to.</summary>
    protected abstract SumatraLayout Layout { get; }

    /// <summary>The image a key for <paramref name="layout"/> shows in <paramref name="state"/>.</summary>
    internal static uint ImageStateFor(SumatraState state, SumatraLayout layout) => state switch
    {
        _ when state == SumatraState.None => OffState,
        // A document is open but the layout is unknown: a SumatraPDF before 3.7.
        { Layout: null } => OnState,
        _ => state.Layout == layout ? OnState : OffState,
    };

    public override void Dispose() => _subscription.Dispose();
}

[PluginActionId("com.jkommer.sumatra.singlepageview")]
public class SinglePageViewAction(ISDConnection connection, InitialPayload payload) : ViewKeyAction(connection, payload)
{
    protected override string Command => "[CmdSinglePageView]";
    protected override SumatraLayout Layout => SumatraLayout.SinglePage;
}

/// <summary>Two pages side by side, starting with pages 1 and 2.</summary>
[PluginActionId("com.jkommer.sumatra.facingview")]
public class FacingViewAction(ISDConnection connection, InitialPayload payload) : ViewKeyAction(connection, payload)
{
    protected override string Command => "[CmdFacingView]";
    protected override SumatraLayout Layout => SumatraLayout.Facing;
}

/// <summary>Two pages side by side with the cover on its own, so double-page spreads line up.</summary>
[PluginActionId("com.jkommer.sumatra.bookview")]
public class BookViewAction(ISDConnection connection, InitialPayload payload) : ViewKeyAction(connection, payload)
{
    protected override string Command => "[CmdBookView]";
    protected override SumatraLayout Layout => SumatraLayout.Book;
}
