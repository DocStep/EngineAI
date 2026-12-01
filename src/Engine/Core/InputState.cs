using System.Numerics;
using Silk.NET.Input;
using Silk.NET.Windowing;

namespace Engine;

/// <summary>Thin polling layer over Silk.NET input: held keys, edge-triggered key presses, raw mouse delta and wheel.</summary>
public sealed class InputState : IDisposable
{
    private readonly IInputContext _input;
    private readonly IKeyboard _keyboard;
    private readonly IMouse _mouse;
    private readonly HashSet<Key> _held = [];
    private Vector2 _mouseDelta;
    private Vector2? _lastMousePosition;
    private float _scroll;

    public event Action<Key>? KeyPressed;

    public bool MouseCaptured { get; private set; }
    public Vector2 MouseDelta => _mouseDelta;
    public float ScrollDelta => _scroll;

    public InputState(IWindow window)
    {
        _input = window.CreateInput();
        _keyboard = _input.Keyboards.Count > 0
            ? _input.Keyboards[0]
            : throw new InvalidOperationException("No keyboard detected.");
        _mouse = _input.Mice.Count > 0
            ? _input.Mice[0]
            : throw new InvalidOperationException("No mouse detected.");

        _keyboard.KeyDown += OnKeyDown;
        _keyboard.KeyUp += (_, key, _) => _held.Remove(key);
        _mouse.MouseMove += (_, position) =>
        {
            if (!MouseCaptured) return;

            if (_lastMousePosition is { } last)
            {
                _mouseDelta += position - last;
            }

            _lastMousePosition = position;
        };
        _mouse.Scroll += (_, wheel) => _scroll += wheel.Y;

        SetCapture(true);
    }

    private void OnKeyDown(IKeyboard keyboard, Key key, int scancode)
    {
        if (_held.Add(key)) KeyPressed?.Invoke(key);
    }

    public bool IsDown(Key key) => _held.Contains(key);

    public void SetCapture(bool captured)
    {
        MouseCaptured = captured;
        _mouse.Cursor.CursorMode = captured ? CursorMode.Raw : CursorMode.Normal;
        _mouseDelta = Vector2.Zero;
        _lastMousePosition = null;
    }

    /// <summary>Clears per-frame accumulators. Call after the frame has consumed them.</summary>
    public void EndFrame()
    {
        _mouseDelta = Vector2.Zero;
        _scroll = 0f;
    }

    public void Dispose()
    {
        _mouse.Cursor.CursorMode = CursorMode.Normal;
        _input.Dispose();
    }
}
