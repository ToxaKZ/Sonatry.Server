using Terminal.Gui.Views;

namespace Sonatry.Tui;

public sealed record TuiCaptureSource(AudioCaptureStatus Status, CheckBox Selected, DropDownList Devices)
{
    public AudioCaptureSelection Selection()
    {
        var device = Status.Devices.FirstOrDefault(item => item.Name == Devices.Value)
            ?? throw new SonatryException("capture_device_unavailable", "Выберите устройство для " + Status.DisplayName);
        return new(Status.SourceId, device.Id, Status.SourceId);
    }
}
