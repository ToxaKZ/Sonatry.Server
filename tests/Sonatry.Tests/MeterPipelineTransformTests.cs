using Sonatry.Audio.Meter;
using Xunit;

namespace Sonatry.Tests;

public sealed class MeterPipelineTransformTests
{
    [Fact]
    public void ExpandsOnlyTheSelectedTrackAndRetainsTheOtherGraph()
    {
        var untouched = new TrackInput("plain", "wav", "plain.wav");
        var request = new SessionRequest("Mixed sources", [new("metered", "levels", "metered.wav"), untouched], new());
        var result = new MeterPipelineTransform("levels", "wav").Transform(request);
        Assert.Equal(untouched, result.Tracks[1]);
        var metered = result.Tracks[0];
        Assert.Equal("wav", metered.SourceId);
        Assert.Null(request.Tracks[0].Pipeline);
        var graph = metered.Pipeline!;
        Assert.Contains(graph.Nodes, node => node.ModuleId == "levels");
        Assert.Contains(graph.Connections!, edge => edge.FromNode == "source" && edge.ToNode == "meter1");
        Assert.Contains(graph.Connections!, edge => edge.FromNode == "meter1" && edge.ToNode == "segmenter");
        Assert.Contains(graph.Outputs!, output => output.Name == "levels.meter" && output.Port == "audio.meter");
        Assert.Contains(graph.Outputs!, output => output.Name == "transcript");
    }

    [Fact]
    public void InsertsIntoAnExplicitGraphWithoutReplacingOtherProcessors()
    {
        var graph = new PipelineDefinition([new("input", "source:levels"), new("gain", "gain"), new("asr", "recognizer:whisper")],
            [new("input", "audio.frame", "gain", "audio.frame"), new("gain", "speech.segment", "asr", "speech.segment")],
            [new("asr", "transcript.segment")]);
        var request = new SessionRequest("Custom graph", [new TrackInput("audio", "levels", "file.wav") { Pipeline = graph }], new());
        var expanded = new MeterPipelineTransform("levels", "wav").Transform(request).Tracks[0].Pipeline!;
        Assert.Contains(expanded.Connections!, edge => edge.FromNode == "meter1" && edge.ToNode == "gain");
        Assert.Contains(expanded.Connections!, edge => edge.FromNode == "gain" && edge.ToNode == "asr");
        Assert.Equal("source:levels", graph.Nodes[0].ModuleId);
    }
}
