# server-obs-monitor Specification

## Purpose

Connects to the OBS Studio WebSocket v5 server, monitors stream and recording state, tracks reconnect attempts and dropped frame thresholds, and ingests live audio volume meters.

## Requirements

### Requirement: OBS Studio WebSocket v5 Connection and Reconnection
The OBS monitor SHALL maintain an authenticated WebSocket connection to OBS Studio v5 using configured host, port, and password parameters, and automatically attempt reconnections on connection failure or drop using the configured retry timeout. Connection retry attempts SHALL be executed using a single-flight mechanism that prevents overlapping tasks, token disposal collisions, or socket leakage. When the application launches before OBS Studio, the monitor SHALL continue periodic single-flight retries every retry timeout period until OBS starts.

#### Scenario: Successful connection to OBS Studio
- **WHEN** the server launches or reconnect timer elapses and OBS Studio is running with WebSocket server enabled
- **THEN** the OBS monitor authenticates, establishes an active session, and clears any `obs disconnected` alerts

#### Scenario: OBS Studio not running or unreachable
- **WHEN** the WebSocket connection attempt fails or disconnects unexpectedly
- **THEN** the monitor marks OBS state as disconnected, broadcasts `obs disconnected` with tooltip "OBS is not running", and schedules a single reconnect attempt based on the retry timeout

#### Scenario: Periodic reconnection retry when launched before OBS Studio
- **WHEN** the application starts before OBS Studio is launched
- **THEN** the OBS monitor periodically executes single-flight connection attempts every retry timeout period without accumulating concurrent tasks, and automatically connects, authenticates, and clears the `obs disconnected` alert once OBS Studio starts

#### Scenario: Runtime adjustment of retry timeout
- **WHEN** the user adjusts the retry timeout setting in application settings
- **THEN** the updated retry timeout is applied immediately to subsequent reconnection intervals without restarting the application, in both Server and Single-PC Client modes

#### Scenario: OBS monitoring suspension during pause
- **WHEN** application monitoring is paused
- **THEN** active connection attempts and polling are suspended, and upon resuming, connection attempts are restarted cleanly

### Requirement: Stream and Output Health Monitoring
The OBS monitor SHALL periodically query `GetStreamStatus` and `GetStats` each second when an output is active, and evaluate reconnection attempts and dropped frame rates against the configured threshold over a user-configured evaluation window (defaulting to 5 seconds, configurable from 1 to 300 seconds).

#### Scenario: Stream reconnection detection
- **WHEN** streaming is active and OBS reports an increasing reconnect attempts counter
- **THEN** the monitor broadcasts `obs reconnecting` status with tooltip "OBS reconnecting", clearing when reconnection completes or streaming stops

#### Scenario: Network dropped frames threshold exceeded
- **WHEN** the number of dropped frames due to network congestion in the configured evaluation window exceeds the configured threshold
- **THEN** the monitor broadcasts `obs network issue` status with tooltip "OBS network issue"

#### Scenario: Network dropped frames recovery
- **WHEN** the network dropped frame rate drops and remains below the threshold for at least 5 consecutive seconds
- **THEN** the monitor clears the `obs network issue` alert

#### Scenario: Render or encoder lag dropped frames exceeded
- **WHEN** skipped frames due to rendering lag or encoder overload exceed the configured threshold in the configured evaluation window
- **THEN** the monitor broadcasts `obs render issue` status with tooltip "OBS render issue"

#### Scenario: Render or encoder lag recovery
- **WHEN** render and encoder dropped frame rates remain below the threshold for at least 5 consecutive seconds
- **THEN** the monitor clears the `obs render issue` alert

#### Scenario: Stream or recording stops
- **WHEN** active stream or recording outputs stop
- **THEN** output-specific alerts (`obs reconnecting` and `obs network issue`) are cleared immediately

#### Scenario: Evaluation period changed at runtime
- **WHEN** the user updates the evaluation period in settings
- **THEN** the rolling counter updates its evaluation window duration dynamically to the new value without reconnecting to OBS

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
