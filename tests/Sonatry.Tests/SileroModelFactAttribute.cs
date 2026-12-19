using Xunit;

namespace Sonatry.Tests;

public sealed class SileroModelFactAttribute : FactAttribute
{
    public SileroModelFactAttribute()
    {
        if (!File.Exists(Environment.GetEnvironmentVariable("SONATRY_SILERO_MODEL")) ||
            !File.Exists(Environment.GetEnvironmentVariable("SONATRY_SILERO_WAV")))
            Skip = "Set SONATRY_SILERO_MODEL and SONATRY_SILERO_WAV to a local Silero ONNX model and public speech WAV.";
    }
}
