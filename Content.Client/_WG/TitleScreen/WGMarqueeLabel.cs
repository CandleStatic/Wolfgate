using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.TitleScreen;

/// <summary>
/// One line of text cut to the width it is given. While the pointer is over it, text too long to fit scrolls across
/// and back, pausing at each end; it slides home when the pointer leaves.
/// </summary>
public sealed class WGMarqueeLabel : Control
{
    /// <summary>Scroll speed while hovered, in UI units per second.</summary>
    private const float Speed = 36f;

    /// <summary>Seconds held at each end before turning back.</summary>
    private const float Hold = 0.9f;

    /// <summary>Speed of the slide home once the pointer leaves.</summary>
    private const float ReturnSpeed = 260f;

    private readonly Label _label;
    private bool _hovered;
    private float _offset;
    private float _held;
    private int _direction = 1;

    public string? Text
    {
        get => _label.Text;
        set
        {
            _label.Text = value;
            _offset = 0;
            InvalidateMeasure();
        }
    }

    public Color? FontColorOverride
    {
        get => _label.FontColorOverride;
        set => _label.FontColorOverride = value;
    }

    public WGMarqueeLabel()
    {
        RectClipContent = true;
        HorizontalExpand = true;
        // Pass, so hovering reaches this control while clicks still reach the row button underneath.
        MouseFilter = MouseFilterMode.Pass;
        _label = new Label { MouseFilter = MouseFilterMode.Ignore };
        AddChild(_label);
    }

    /// <summary>How far the text runs past the visible width, in UI units.</summary>
    private float Overflow => MathF.Max(0, _label.DesiredSize.X - Size.X);

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _label.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
        return new Vector2(MathF.Min(_label.DesiredSize.X, availableSize.X), _label.DesiredSize.Y);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        _label.Arrange(UIBox2.FromDimensions(new Vector2(-_offset, 0), new Vector2(_label.DesiredSize.X, finalSize.Y)));
        return finalSize;
    }

    protected override void MouseEntered()
    {
        base.MouseEntered();
        _hovered = true;
        _held = 0;
        _direction = 1;
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _hovered = false;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var overflow = Overflow;
        var before = _offset;

        if (!_hovered || overflow <= 0)
        {
            _offset = MathF.Max(0, _offset - ReturnSpeed * args.DeltaSeconds);
        }
        else if (_held < Hold)
        {
            _held += args.DeltaSeconds;
        }
        else
        {
            _offset += _direction * Speed * args.DeltaSeconds;
            if (_offset >= overflow || _offset <= 0)
            {
                _offset = Math.Clamp(_offset, 0, overflow);
                _direction = -_direction;
                _held = 0;
            }
        }

        if (!MathHelper.CloseTo(before, _offset))
            InvalidateArrange();
    }
}
