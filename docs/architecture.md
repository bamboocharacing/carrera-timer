# Architecture

This document describes how Carrera Timer is structured. The requirements are in the [README](../README.md), and the track protocol is in [Carrera Control Unit](control-unit.md).

## Overview
The app consists of small libraries with the user interface on top. Only the Bluetooth library and the programs depend on Windows.

```mermaid
flowchart TD
    App["App (WPF)"] --> Racing["Racing"]
    App --> Storage["Storage (SQLite)"]
    App --> Bluetooth["Bluetooth"]
    Logger["TrackLogger (console)"] --> Bluetooth
    Logger --> ControlUnit["ControlUnit"]
    Racing --> ControlUnit
    Storage --> Racing
    Bluetooth --> ControlUnit
```

An arrow means "depends on".

| Project | Responsibility |
|---|---|
| `CarreraTimer.ControlUnit` | Protocol, client, background connection and simulated track |
| `CarreraTimer.Bluetooth` | AppConnect connection using the Windows Bluetooth API |
| `CarreraTimer.Racing` | Sessions, laps, sections, ordering and race rules |
| `CarreraTimer.Storage` | Tracks, players, cars, settings and lap records |
| `CarreraTimer.App` | Setup pages, timing display and languages |
| `CarreraTimer.TrackLogger` | Console tool that records what the Control Unit (CU) sends |

The protocol, racing and storage libraries each have a test project in `tests`.

## Components

### ControlUnit
- `FrameCodec` converts between bytes and messages. It has no state.
- `IControlUnitTransport` sends and receives raw frames. It hides whether the track is real or simulated.
- `ControlUnitClient` sends a request, waits for the answer and handles timeouts, late answers and repeated events.
- `TrackConnection` polls in the background, runs commands between two polls and reconnects.
- `SimulatedTransport` behaves like a CU with up to six cars, start lights, Check Lanes and a pit lane.
- `TimerMessage` and `StatusMessage` are the decoded answers.

### Bluetooth
- `BluetoothControlUnitScanner` finds the CU.
- `BluetoothTransport` implements `IControlUnitTransport` over Bluetooth LE.

### Racing
- `Session` applies the rules of a training, qualification or race. It follows the start lights, so the START button on the CU works as well.
- `Competitor` holds the laps, sections, fuel and pit stops of one player.

### Storage
- `Database` reads and writes one SQLite file. Deleted players and cars are only hidden, so their records remain. `SchemaUpdates` upgrades older files when the app starts.

### App
- Each page has a view and a view model (MVVM with CommunityToolkit.Mvvm).
- `AppServices` holds the database, the connection and the settings.
- `TimingViewModel` runs a session and sends its commands.
- `Hotkey` gives a button its hotkey and shows it on the button. Only visible and enabled buttons react, so pages can reuse keys.
- `Localizer` provides the texts from `Resources/Strings.resx`. To add a language, add a `Strings.{code}.resx` file and its code in `Localizer`.

## How a lap reaches the screen

```mermaid
sequenceDiagram
    participant UI as Timing display
    participant Engine as Racing
    participant Client as TrackConnection
    participant CU as Control Unit
    loop Whole session
        Client->>CU: Poll
        CU-->>Client: Timer event or status
        Client->>Engine: Decoded message
        Engine->>UI: Updated standings
    end
```

1. A background loop polls the CU for as long as the app is connected.
2. The client decodes the answer, marks repeated events and notes when it arrived.
3. The message is handed to the UI thread, where the session updates laps, sections, fuel, pit status and order. A slow screen cannot delay polling.
4. The timing display shows the new state 10 times per second.

## Design rules
- **The CU decides what counts.** The app never adds, infers or corrects laps. A repeated message is the same event, so it is ignored.
- **Lap and section times use CU timestamps,** not the PC clock. The only exception is the start of lap 1 in a race (see [Open design points](#open-design-points)).
- **One request at a time.** Commands such as setting the speed go through the same loop as polling.
- **Race logic does not depend on Bluetooth, storage or the UI,** so all rules can be tested automatically.
- **Hardware is optional.** Features adapt to what the CU reports, such as a pit lane or lap counter.
- **The app owns the car settings,** because speed and brake cannot be read from the CU. It sends speed and brake again after every connection. Fuel is only sent before the start, because it would refuel the cars during a race.

## Connection problems
- **No answer within 1 second:** the client reports a timeout. If the answer arrives late, the next poll returns it, so no event is lost.
- **Damaged message:** it is reported as an error and skipped.
- **Connection lost:** the transport reports an error, and the program reconnects. The track logger also reconnects after 5 timeouts in a row.

After a reconnect, crossings may have been missed. The track logger therefore starts timing again at the next crossing. A session continues after a reconnect with the laps the app knows.

## Data model

| Entity | Content |
|---|---|
| Track | Name, length, positions of up to 2 Check Lanes |
| Player | Name, short name, last used color, last used car |
| Car | Name, scale. One built-in default car |
| Player and car settings | Speed, brake and fuel for one player with one car |
| Controller color | Color and controller address, for the whole app |
| Lap | Track, player, car, lap time, date, mode, and whether the track was simulated. All laps are stored, except lap 1 of a race. The records are the best laps for each combination of track, player and car |
| App settings | Language, last used track, scale speed, simulated track |

## Open design points
1. **Start of lap 1 in a race.** The CU sends no timestamp for the green light. The app notes when it sees the light change and converts that moment to the CU clock at the first crossing. This only affects lap 1. Check with a real start how exact it is.
2. **Reconnecting during a race.** The session continues, but crossings during the interruption may be missing. Decide after tests whether the race should pause instead.
3. **Commands.** The expected behavior of START and the timer reset is described in [Carrera Control Unit](control-unit.md#commands) and needs a test on real hardware.

## Decisions

| Decision | Reason |
|---|---|
| .NET 10 and WPF | Windows only, with a full-screen display on a PC or TV |
| Own C# implementation of the protocol | carreralib is written in Python. It serves as the reference. |
| Simulated track | Development and testing without hardware, including Check Lanes, which the test track does not have |
| SQLite | Local storage in a single file, without a server |
| Windows Bluetooth API used directly | [Salar.BluetoothLE](https://github.com/salarcode/BluetoothLE) wraps the same API on Windows. Its benefit is Android, iOS and Linux support, which is not needed. It is also new, and its license is unclear (GPL-3.0 in the repository, MIT in the package). |
