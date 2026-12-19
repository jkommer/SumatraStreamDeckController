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
    private const uint OffState = 0;

    /// <summary>The normal image (state 1).</summary>
    private const uint OnState = 1;

    private readonly IDisposable _subscription;
    private readonly Lock _lock = new();
    private uint? _shownState;

    protected ViewKeyAction(ISDConnection connection, InitialPayload payload) : base(connection, payload)
        => _subscription = SumatraStatePoller.Instance.Subscribe(OnStateChanged);

    /// <summary>The layout this key switches to.</summary>
    protected abstract SumatraLayout Layout { get; }

    private void OnStateChanged(SumatraState state)
    {
        var wanted = state switch
        {
            _ when state == SumatraState.None => OffState,
            // A document is open but the layout is unknown: a SumatraPDF before 3.7.
            { Layout: null } => OnState,
            _ => state.Layout == Layout ? OnState : OffState,
        };
        lock (_lock)
        {
            if (_shownState == wanted)
            {
                return;
            }

            _shownState = wanted;
        }

        _ = SetStateAsync(wanted);
    }

    private async Task SetStateAsync(uint state)
    {
        try
        {
            await Connection.SetStateAsync(state);
        }
        catch (Exception ex)
        {
            LogHelper.Log(TracingLevel.ERROR, $"{GetType().Name}: SetState failed: {ex}");
        }
    }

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
