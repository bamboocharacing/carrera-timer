# Architecture

This document describes how Carrera Timer is structured. The requirements are in the [README](../README.md), and the track protocol is in [Carrera Control Unit](control-unit.md).

## Overview
The app consists of small libraries with the user interface on top. Only the Bluetooth library and the programs depend on Windows.

```mermaid
flowchart TD
    App["App (WPF) - planned"] --> Racing["Racing - planned"]
    App --> Storage["Storage (SQLite) - planned"]
    App --> Bluetooth["Bluetooth"]
    Logger["TrackLogger (console)"] --> Bluetooth
    Logger --> ControlUnit["ControlUnit"]
    Racing --> ControlUnit
    Storage --> Racing
    Bluetooth --> ControlUnit
```

An arrow means "depends on".

| Project | Status | Responsibility |
|---|---|---|
| `CarreraTimer.ControlUnit` | Available | Protocol, client and simulated track |
| `CarreraTimer.Bluetooth` | Available | AppConnect connection using the Windows Bluetooth API |
| `CarreraTimer.TrackLogger` | Available | Console tool that records what the Control Unit (CU) sends |
| `CarreraTimer.ControlUnit.Tests` | Available | Automated tests for the protocol and client |
| `CarreraTimer.Racing` | Planned | Sessions, laps, sections, ordering and race rules |
| `CarreraTimer.Storage` | Planned | Tracks, players, cars, settings and lap records |
| `CarreraTimer.App` | Planned | Setup screens, timing display and languages |

Planned names and details may change during implementation.

## Available components

### ControlUnit
- `FrameCodec` converts between bytes and messages. It has no state.
- `IControlUnitTransport` sends and receives raw frames. It hides whether the track is real or simulated.
- `ControlUnitClient` sends a request, waits for the answer and handles timeouts, late answers and repeated events.
- `SimulatedTransport` behaves like a CU with two cars, Check Lanes and a pit lane.
- `TimerMessage` and `StatusMessage` are the decoded answers.

### Bluetooth
- `BluetoothControlUnitScanner` finds the CU.
- `BluetoothTransport` implements `IControlUnitTransport` over Bluetooth LE.

## How a lap reaches the screen

```mermaid
sequenceDiagram
    participant UI as Timing display (planned)
    participant Engine as Racing (planned)
    participant Client as ControlUnitClient
    participant CU as Control Unit
    loop Whole session
        Client->>CU: Poll
        CU-->>Client: Timer event or status
        Client->>Engine: Decoded message
        Engine->>UI: Updated standings
    end
```

1. A background loop polls the CU for as long as the app is connected.
2. The client decodes the answer and marks repeated events.
3. The racing engine updates laps, sections, fuel, pit status and order.
4. The UI shows the new state. It never talks to the CU directly, so a slow screen cannot delay polling.

## Design rules
- **The CU decides what counts.** The app never adds, infers or corrects laps. A repeated message is the same event, so it is ignored.
- **Lap and section times use CU timestamps only,** never the PC clock.
- **One request at a time.** Commands such as setting the speed go through the same loop as polling.
- **Race logic does not depend on Bluetooth, storage or the UI,** so all rules can be tested automatically.
- **Hardware is optional.** Features adapt to what the CU reports, such as a pit lane or lap counter.
- **The app owns the car settings,** because speed and brake cannot be read from the CU. It sends them again after every connection.

## Connection problems
- **No answer within 1 second:** the client reports a timeout. If the answer arrives late, the next poll returns it, so no event is lost.
- **Damaged message:** it is reported as an error and skipped.
- **Connection lost:** the transport reports an error, and the program reconnects. The track logger also reconnects after 5 timeouts in a row.

After a reconnect, crossings may have been missed. The track logger therefore starts timing again at the next crossing. How a running race continues is still open.

## Planned data model

| Entity | Content |
|---|---|
| Track | Name, length, up to 3 sections |
| Player | Name, short name, last used color, last used car |
| Car | Name |
| Player and car settings | Speed, brake and fuel for one player with one car |
| Controller color | Color and controller address, for the whole app |
| Lap record | Track, player, car, lap time, date, mode |
| App settings | Language, last used track |

## Open design points
1. **Start of lap 1 in a race.** Lap 1 should start at the green light, but the CU sends no timestamp for it. The app only sees the start light change in the status. Options:
   - Start lap 1 at the first finish line crossing. This is exact but differs from the current requirement.
   - Estimate the green light from the status change. This is less exact, and affects only lap 1 and the total race time.
   - Reset the CU timer at the start, if tests show that this sets the clock to zero.
2. **Reconnecting during a race.** Decide whether the race continues, pauses or is stopped.
3. **Pausing.** Confirm on real hardware how the CU behaves when START is pressed during a race.

## Decisions

| Decision | Reason |
|---|---|
| .NET 10 and WPF | Windows only, with a full-screen display on a PC or TV |
| Own C# implementation of the protocol | carreralib is written in Python. It serves as the reference. |
| Simulated track | Development and testing without hardware, including Check Lanes, which the test track does not have |
| SQLite | Local storage in a single file, without a server |
