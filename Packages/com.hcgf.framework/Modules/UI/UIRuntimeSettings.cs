using System;

namespace HCGF.UI
{
    /// <summary>
    /// Pure-C# runtime UI scaler settings (reference resolution and match ratio).
    /// </summary>
    [Serializable]
    public sealed class UIRuntimeSettings
    {
        public float ReferenceWidth { get; set; } = 1080f;
        public float ReferenceHeight { get; set; } = 1920f;
        public bool ExpandToFit { get; set; }
        public float MatchWidthOrHeight { get; set; } = 0f;
    }
}
