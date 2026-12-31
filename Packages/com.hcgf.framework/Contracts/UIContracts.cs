using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HCGF.Contracts.Modules;

namespace HCGF.Contracts.UI
{
    public readonly struct SafeAreaRect : IEquatable<SafeAreaRect>
    {
        public float X { get; }
        public float Y { get; }
        public float Width { get; }
        public float Height { get; }

        public SafeAreaRect(float x, float y, float width, float height)
        {
            X = x; Y = y; Width = width; Height = height;
        }

        public bool Equals(SafeAreaRect other)
            => X.Equals(other.X) && Y.Equals(other.Y) && Width.Equals(other.Width) && Height.Equals(other.Height);
        public override bool Equals(object obj) => obj is SafeAreaRect other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y, Width, Height);
    }

    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public float X { get; }
        public float Y { get; }
        public Vec2(float x, float y) { X = x; Y = y; }
        public bool Equals(Vec2 other) => X.Equals(other.X) && Y.Equals(other.Y);
        public override bool Equals(object obj) => obj is Vec2 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y);
    }

    public readonly struct ColorRgba32 : IEquatable<ColorRgba32>
    {
        public uint Value { get; }
        public ColorRgba32(uint value) => Value = value;
        public static readonly ColorRgba32 White = new ColorRgba32(0xFFFFFFFFu);
        public bool Equals(ColorRgba32 other) => Value == other.Value;
        public override bool Equals(object obj) => obj is ColorRgba32 other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
    }

    public interface IWindowView
    {
        void SetVisible(bool visible);
        void DestroyView();
    }

    public interface IWindowPresenter : IDisposable
    {
        UILayer Layer { get; }
        bool CacheOnClose { get; }
        bool Fullscreen { get; }
        bool CloseOnBack { get; }
        bool IsOpen { get; }
        UniTask OpenInternalAsync(object args, CancellationToken ct);
        void BeginClose();
        void CloseInternal();
    }

    public interface IWindowDescriptorConfigurable
    {
        void ApplyDescriptor(RegisteredWindowDescriptor descriptor);
    }

    public sealed class WindowFactoryRegistration
    {
        public Type PresenterType { get; }
        public Func<IWindowPresenter> Factory { get; }

        public WindowFactoryRegistration(Type presenterType, Func<IWindowPresenter> factory)
        {
            PresenterType = presenterType ?? throw new ArgumentNullException(nameof(presenterType));
            Factory = factory ?? throw new ArgumentNullException(nameof(factory));
        }
    }

    public interface IUIService
    {
        int OpenCount { get; }
        UniTask<TPresenter> OpenAsync<TPresenter>(CancellationToken ct = default) where TPresenter : class, IWindowPresenter;
        UniTask<TPresenter> OpenAsync<TPresenter, TArgs>(TArgs args, CancellationToken ct = default) where TPresenter : class, IWindowPresenter;
        bool Close<TPresenter>() where TPresenter : class, IWindowPresenter;
        bool HandleBackPressed();
    }

    /// <summary>
    /// L0 business-facing UI facade unifying window navigation, red dots, and popup queueing.
    /// </summary>
    public interface IUI : IUIService
    {
        IRedDotService RedDots { get; }
        IPopupQueue Popups { get; }
        bool HandleBack();
        UniTask<bool> CloseAsync<TPresenter>(CancellationToken ct = default) where TPresenter : class, IWindowPresenter;
    }

    public interface IRedDotService
    {
        void SetCount(string path, int count);
        int GetCount(string path);
        IDisposable Subscribe(string path, Action<int> onChanged);
    }

    public interface IPopupQueue
    {
        void Enqueue(int priority, Func<bool> canShow, Func<CancellationToken, UniTask> showAction);
        void Pause();
        void Resume();
        void Clear();
    }
}
