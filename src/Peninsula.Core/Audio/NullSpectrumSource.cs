using Peninsula.Core.Platform;

namespace Peninsula.Core.Audio;

/// <summary>A spectrum source for platforms without one: never supported, never produces frames.</summary>
public sealed class NullSpectrumSource : ISpectrumSource
{
    public bool IsSupported => false;

    public int BandCount => 5;

#pragma warning disable CS0067 // Never raised: there is nothing to capture.
    public event EventHandler<float[]>? Frame;

    public event EventHandler? Failed;
#pragma warning restore CS0067

    public void StartCapture()
    {
    }

    public void StopCapture()
    {
    }

    public void Dispose()
    {
    }
}
