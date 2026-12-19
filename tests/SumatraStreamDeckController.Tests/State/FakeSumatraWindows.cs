using SumatraStreamDeckController.State;

namespace SumatraStreamDeckController.Tests.State;

/// <summary>
/// An <see cref="ISumatraWindows"/> for tests: SumatraPDF frame windows are made-up handles. Thread-safe, since the DDE
/// client looks at it from its own thread.
/// </summary>
internal sealed class FakeSumatraWindows : ISumatraWindows
{
    private readonly Lock _lock = new();
    private readonly List<IntPtr> _frames = [];
    private readonly HashSet<IntPtr> _hung = [];
    private readonly Dictionary<IntPtr, IntPtr> _helpers = [];
    private readonly Dictionary<IntPtr, SumatraState> _states = [];
    private readonly List<IntPtr> _read = [];

    /// <summary>The frame windows <see cref="Read"/> was called for, in order.</summary>
    public IReadOnlyList<IntPtr> ReadWindows
    {
        get
        {
            lock (_lock)
            {
                return [.. _read];
            }
        }
    }

    /// <summary>Sets the open frame windows, topmost first.</summary>
    public void SetFrames(params IntPtr[] frames)
    {
        lock (_lock)
        {
            _frames.Clear();
            _frames.AddRange(frames);
        }
    }

    /// <summary>Marks <paramref name="frame"/> as a window Windows reports as hung.</summary>
    public void SetHung(IntPtr frame)
    {
        lock (_lock)
        {
            _hung.Add(frame);
        }
    }

    /// <summary>Makes <paramref name="helper"/> a non-frame window of <paramref name="frame"/>'s process.</summary>
    public void SetHelper(IntPtr helper, IntPtr frame)
    {
        lock (_lock)
        {
            _helpers[helper] = frame;
        }
    }

    /// <summary>What reading <paramref name="frame"/> returns.</summary>
    public void SetState(IntPtr frame, SumatraState state)
    {
        lock (_lock)
        {
            _states[frame] = state;
        }
    }

    public IntPtr FindWindow()
    {
        lock (_lock)
        {
            return _frames.Count == 0 ? IntPtr.Zero : _frames[0];
        }
    }

    public bool IsFrame(IntPtr window)
    {
        lock (_lock)
        {
            return window != IntPtr.Zero && _frames.Contains(window);
        }
    }

    public IntPtr FrameOf(IntPtr window)
    {
        lock (_lock)
        {
            return _frames.Contains(window) ? window : _helpers.GetValueOrDefault(window);
        }
    }

    public bool AnyResponsiveWindow()
    {
        lock (_lock)
        {
            return _frames.Any(frame => !_hung.Contains(frame));
        }
    }

    public SumatraState Read(IntPtr frame)
    {
        lock (_lock)
        {
            _read.Add(frame);
            return _states.GetValueOrDefault(frame, SumatraState.None);
        }
    }
}
