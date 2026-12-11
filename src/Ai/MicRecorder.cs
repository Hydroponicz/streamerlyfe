using Godot;

namespace StreamerLyfe;

/// <summary>Push-to-talk recording from the default microphone via an AudioEffectRecord bus.</summary>
public partial class MicRecorder : Node
{
    private const string BusName = "MicCapture";
    private AudioEffectRecord _record;
    private AudioStreamPlayer _player;

    public bool IsRecording => _record != null && _record.IsRecordingActive();

    public override void _Ready()
    {
        int idx = AudioServer.GetBusIndex(BusName);
        if (idx < 0)
        {
            AudioServer.AddBus();
            idx = AudioServer.BusCount - 1;
            AudioServer.SetBusName(idx, BusName);
            AudioServer.SetBusMute(idx, true); // never play your own voice back
            _record = new AudioEffectRecord();
            AudioServer.AddBusEffect(idx, _record);
        }
        else
        {
            _record = AudioServer.GetBusEffect(idx, 0) as AudioEffectRecord;
        }
        _player = new AudioStreamPlayer { Stream = new AudioStreamMicrophone(), Bus = BusName, Name = "MicInput" };
        AddChild(_player);
    }

    public void Start()
    {
        if (_record == null) return;
        if (!_player.Playing) _player.Play();
        _record.SetRecordingActive(true);
    }

    /// <summary>Stops recording and returns a 16 kHz mono WAV, or null if it was silent or too short.</summary>
    public byte[] StopAsWhisperWav()
    {
        if (_record == null || !_record.IsRecordingActive()) return null;
        _record.SetRecordingActive(false);
        var rec = _record.GetRecording();
        if (rec == null) return null;
        var data = rec.Data;
        int channels = rec.Stereo ? 2 : 1;
        float seconds = data.Length / (2f * channels * rec.MixRate);
        if (seconds < 0.3f || WavUtil.Rms(data) < 0.004f)
            return null;
        return WavUtil.ToWhisperWav(data, rec.MixRate, rec.Stereo);
    }
}
