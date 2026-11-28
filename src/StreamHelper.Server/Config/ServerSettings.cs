using System.Text.Json;
using System.Text.Json.Serialization;
using StreamHelper.Shared.Common;
using StreamHelper.Shared.Obs;
using StreamHelper.Shared.Protocol;

namespace StreamHelper.Server.Config;

[JsonSerializable(typeof(ServerSettings))]
internal partial class ServerSettingsJsonContext : JsonSerializerContext
{
}

public sealed class ServerSettings
{
    public const string SettingsFileName = "stream-helper-server-settings.json";

    public bool RunOnStartup { get; set; }
    public string? MicrophoneId { get; set; }
    public string? MicrophoneName { get; set; }
    public int Port { get; set; } = ProtocolConstants.DefaultPort;
    public int RetryTimeout { get; set; } = ProtocolConstants.DefaultRetryTimeoutSeconds;
    public bool IsPaused { get; set; }
    public bool DebugLogging { get; set; }

    public string ObsIp { get; set; } = "127.0.0.1";
    public int ObsPort { get; set; } = 4455;
    public string ObsPassword { get; set; } = string.Empty;
    public int SkippedFramesThreshold { get; set; } = ObsSettingsConstants.DefaultSkippedFramesThreshold;
    public int SkippedFramesPeriodSeconds { get; set; } = ObsSettingsConstants.DefaultSkippedFramesPeriodSeconds;
    public string? ObsAudioDevice { get; set; }
    public bool AudioIssueDetectionEnabled { get; set; } = true;
    public double AudioMatchToleranceDb { get; set; } = 20;
    public bool SimpleAudioIssueDetection { get; set; }
    public double AudioLagWindowSeconds { get; set; } = 1.0;
    public int? SettingsWindowX { get; set; }
    public int? SettingsWindowY { get; set; }

    [JsonIgnore]
    public string? SettingsDirectory { get; set; }

    public static string GetFilePath(string? directory = null)
    {
        var baseDir = directory ?? AppDomain.CurrentDomain.BaseDirectory;
        return Path.Combine(baseDir, SettingsFileName);
    }

    public static ServerSettings Load(string? directory = null)
    {
        var path = GetFilePath(directory);
        if (File.Exists(path))
        {
            try
            {
                var json = File.ReadAllText(path);
                var settings = JsonSerializer.Deserialize(json, ServerSettingsJsonContext.Default.ServerSettings);
                if (settings != null)
                {
                    settings.SettingsDirectory = directory;
                    if (settings.Port is < 1 or > 65535) settings.Port = ProtocolConstants.DefaultPort;
                    if (settings.RetryTimeout < 1) settings.RetryTimeout = ProtocolConstants.DefaultRetryTimeoutSeconds;
                    settings.SkippedFramesThreshold = Math.Clamp(
                        settings.SkippedFramesThreshold < ObsSettingsConstants.MinSkippedFramesThreshold ? ObsSettingsConstants.DefaultSkippedFramesThreshold : settings.SkippedFramesThreshold,
                        ObsSettingsConstants.MinSkippedFramesThreshold,
                        ObsSettingsConstants.MaxSkippedFramesThreshold);
                    settings.SkippedFramesPeriodSeconds = Math.Clamp(
                        settings.SkippedFramesPeriodSeconds <= 0 ? ObsSettingsConstants.DefaultSkippedFramesPeriodSeconds : settings.SkippedFramesPeriodSeconds,
                        ObsSettingsConstants.MinSkippedFramesPeriodSeconds,
                        ObsSettingsConstants.MaxSkippedFramesPeriodSeconds);
                    settings.AudioMatchToleranceDb = Math.Clamp(settings.AudioMatchToleranceDb, 0, 40);
                    settings.AudioLagWindowSeconds = Math.Clamp(settings.AudioLagWindowSeconds, 0.0, 3.0);
                    if (settings.DebugLogging) AppLogger.IsDebugEnabled = true;
                    AppLogger.Info($"[ServerSettings] Loaded server settings from '{path}'.");
                    AppLogger.Debug($"[ServerSettings] Port={settings.Port}, Mic='{settings.MicrophoneName}', ObsIp={settings.ObsIp}:{settings.ObsPort}, DebugLogging={settings.DebugLogging}, RunOnStartup={settings.RunOnStartup}, SkippedFrames={settings.SkippedFramesThreshold}, SkippedFramesPeriod={settings.SkippedFramesPeriodSeconds}s, AudioIssueDetectionEnabled={settings.AudioIssueDetectionEnabled}, AudioMatchToleranceDb={settings.AudioMatchToleranceDb}, SimpleAudioIssueDetection={settings.SimpleAudioIssueDetection}, AudioLagWindowSeconds={settings.AudioLagWindowSeconds}s, WindowPos=({settings.SettingsWindowX},{settings.SettingsWindowY})");
                    return settings;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error($"[ServerSettings] Failed to load server settings from '{path}'", ex);
            }
        }
        else
        {
            AppLogger.Info($"[ServerSettings] Settings file '{path}' not found; using defaults.");
        }

        return new ServerSettings { SettingsDirectory = directory };
    }

    public void Save(string? directory = null)
    {
        if (!string.IsNullOrEmpty(directory))
        {
            SettingsDirectory = directory;
        }

        var path = GetFilePath(SettingsDirectory);
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(this, ServerSettingsJsonContext.Default.ServerSettings);
            File.WriteAllText(path, json);
            AppLogger.Info($"[ServerSettings] Saved server settings to '{path}'.");
            AppLogger.Debug($"[ServerSettings] Port={Port}, Mic='{MicrophoneName}', ObsIp={ObsIp}:{ObsPort}, DebugLogging={DebugLogging}, RunOnStartup={RunOnStartup}, SkippedFrames={SkippedFramesThreshold}, SkippedFramesPeriod={SkippedFramesPeriodSeconds}s, AudioIssueDetectionEnabled={AudioIssueDetectionEnabled}, AudioMatchToleranceDb={AudioMatchToleranceDb}, SimpleAudioIssueDetection={SimpleAudioIssueDetection}, AudioLagWindowSeconds={AudioLagWindowSeconds}s, WindowPos=({SettingsWindowX},{SettingsWindowY})");
        }
        catch (Exception ex)
        {
            AppLogger.Error($"[ServerSettings] Failed to save server settings to '{path}'", ex);
        }
    }
}
