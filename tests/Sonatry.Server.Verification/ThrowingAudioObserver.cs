namespace Sonatry.Server.Verification;

internal sealed class ThrowingAudioObserver : IAudioFrameObserver
{
    public void Observe(AudioFrame frame) => throw new SonatryException("observer_failed", "Intentional audio observer failure.");
}
