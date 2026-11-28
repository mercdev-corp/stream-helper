## MODIFIED Requirements

### Requirement: OBS Audio Metering Subscription and Device Enumeration
The OBS monitor SHALL enumerate available audio input sources in OBS Studio, support enabling or disabling real-time audio volume metering (defaulting to enabled), subscribe to `EventSubscription::InputVolumeMeters` (`65536`) only when audio metering is enabled (including on `Identify` and via OBS WebSocket v5 `Reidentify` when toggled while connected), and track the active program scene to determine whether the configured capture source is present in the current scene when audio metering is enabled. When audio metering is disabled, the OBS monitor SHALL skip `InputVolumeMeters` subscriptions, ignore incoming volume meter events, and skip active-scene hierarchy checks (`GetCurrentProgramScene`, `GetSceneItemList`, `GetGroupSceneItemList`), while continuing to enumerate audio inputs and monitor target device presence (`OBS capture device disconnected`) and mute state (`OBS capture device muted`).

#### Scenario: Ingest volume meter events
- **WHEN** audio metering is enabled and OBS Studio emits `InputVolumeMeters` events for the configured audio capture input
- **THEN** the monitor extracts the current RMS (dBFS) and peak levels and delivers them to the audio correlation engine

#### Scenario: Live unsubscribe from InputVolumeMeters via Reidentify when disabled
- **WHEN** the OBS monitor is connected and audio metering is disabled at runtime
- **THEN** the monitor sends an OBS WebSocket v5 `Reidentify` (OpCode 3) payload omitting the `InputVolumeMeters` (`65536`) subscription bit, ignores any subsequent `InputVolumeMeters` events, and skips active-scene hierarchy polling

#### Scenario: Live resubscribe to InputVolumeMeters via Reidentify when re-enabled
- **WHEN** the OBS monitor is connected with audio metering disabled and audio metering is re-enabled at runtime
- **THEN** the monitor sends an OBS WebSocket v5 `Reidentify` (OpCode 3) payload including the `InputVolumeMeters` (`65536`) subscription bit and resumes delivering volume meter events and checking active-scene presence

#### Scenario: Connect with audio metering disabled
- **WHEN** the OBS monitor connects and identifies with OBS Studio while audio metering is disabled
- **THEN** the initial `Identify` (OpCode 1) payload omits the `InputVolumeMeters` (`65536`) subscription bit

#### Scenario: Device missing and mute monitoring remain active while audio metering is disabled
- **WHEN** audio metering is disabled and the configured OBS audio capture device is muted or missing from OBS inputs
- **THEN** the monitor continues to report `OBS capture device muted` or `OBS capture device disconnected` accurately

#### Scenario: Configured OBS audio device missing
- **WHEN** the audio capture device configured in settings is not found among active OBS input sources
- **THEN** the monitor reports `device disconnected` with tooltip "OBS capture device disconnected"

#### Scenario: Configured OBS audio device muted
- **WHEN** the target audio input source in OBS is muted
- **THEN** the monitor broadcasts `sound muted` with tooltip "OBS capture device muted"

#### Scenario: Target audio device present in active scene or global
- **WHEN** audio metering is enabled and the target audio device is a global special input or is present within the current program scene (directly or within a scene group/nested scene)
- **THEN** the monitor reports that the target audio device is active in the current scene

#### Scenario: Target audio device not present in active scene
- **WHEN** audio metering is enabled and the target audio device is not a global input and is not present within the current program scene (or any of its groups/nested scenes)
- **THEN** the monitor reports that the target audio device is not active in the current scene and suppresses sound issue alerts
