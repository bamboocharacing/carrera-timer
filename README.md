# Carrera Timer

Carrera Timer is a Windows application that connects to a Carrera digital racetrack through Carrera AppConnect and displays timing information on screen. It saves lap records for each configured track. Up to 6 players are supported. Speed, brake and fuel can be set for each player individually. Players, cars and their settings are persisted.

**Status:** first version. All pages work with the simulated track. The connection to a real track has not been tested yet.

## Race Modes
Three modes are supported:
- Training
- Qualification
- Race

### Lap Counting
- Only laps registered by the Control Unit are counted, in all modes. The app never adds, infers or corrects laps.
- This also applies to the pit lane: driving through it counts as a lap only if the Control Unit registers it.
- If a pass is not registered, the next lap time covers the whole time since the last registered crossing. The app shows it unchanged.

### Training and Qualification
- An optional time limit can be set.
- When the time runs out, each player's current lap still counts.
- Lap 1 starts when the car first crosses the finish line.

### Race
- The number of laps must be configured.
- Lap 1 starts at the green light. Cars line up behind the finish line, so the first crossing does not complete a lap.
- The Control Unit does not report the time of the green light. The app estimates it, so lap 1 is slightly less exact and never counts as a record.
- When the leader completes the configured laps, the race ends. All other players finish their current lap and are then classified.
- The qualification result can optionally be used as the displayed starting order.

### Race Control
- The app can start and pause a session.
- False start detection is planned for a later version.

## Fuel and Pit Stops
Pit stops are part of the race.
- The starting fuel level can be set for each player.
- The current fuel level is displayed for each player, next to their timing information.
- The display shows when a car is in the pit lane and how many pit stops it has made.
- The Control Unit handles pit stops, including fuel consumption, refuelling and the effect of an empty tank. The app only displays the state.
- There is no minimum number of pit stops, and the app adds no penalties.
- The app warns when fuel is low.

## Timing Display
The timing display is full screen by default, on either the PC screen or a connected TV.

In all modes, it shows the following for every player:
- Last lap time
- Best lap time
- Times of the previous 3 laps
- Difference to the player's best lap, shown after each completed lap
- Difference to the best lap for each section, if the track has multiple sections
- Current fuel level
- Pit lane status and number of pit stops

New personal bests and track records are announced in a highlighted label for 10 seconds.

Differences are measured against the player's best lap of the current session, before the lap just completed.

A separate group lists the players in order:
- Training and Qualification: by best lap time
- Race: by actual placement

## Track Setup
- Multiple tracks can be configured. The last used track is the default.
- A track has a name, a length and up to 3 sections. Section boundaries are the finish line and up to 2 Check Lanes.
- The length is used to calculate a car's average speed in km/h, with scale speed as an option. The value is approximate because lanes differ in length.
- Tracks should be importable from a Carrera track builder (source TBD, later version).

## Player Setup
- A player has a name, a short name and a controller color.
- Each controller color is mapped to a controller address once for the whole app.
- The color a player last used is preselected the next time.
- When the app starts, the session page contains the same players as when it was last closed.
- Two active players cannot use the same color. If their last used colors clash, the player added second must choose another one.

## Car Setup
- Cars are stored separately from players.
- Speed, brake and fuel settings are saved for each combination of player and car.
- Selecting a car is optional. The last used car is preselected, otherwise a built-in default car (1:32), which several players can use at the same time.

## Lap Records
- For each track, the records show the best lap of each player with each car. The fastest one is the track record.
- Each record includes the player, car, date and mode.
- Laps from all three modes count, except lap 1 of a race.
- Records of the simulated track are kept separately. The records page shows them while the simulated track is in use.
- A single record can be deleted, for example after a car was placed before the finish line by mistake. The next best lap of the same player and car takes its place.
- All records of a track can be deleted at once. This only affects the real or the simulated records, whichever are shown.

## Languages
- Multiple languages are supported, and the language can be changed in the settings.
- The first version includes English and German.

## Carrera Track Support
Carrera Digital 124/132 tracks with a Control Unit are supported. The connection uses Carrera AppConnect over Bluetooth LE.

All track configurations are supported. The pit lane, lap counter and Check Lanes are optional, and the display adapts to what is available.

The Python library [carreralib](https://github.com/tkem/carreralib) (MIT license) is the reference for the protocol. It shows these constraints:
- Speed, brake and fuel are levels from 0 to 15. The library offers no way to read back the speed and brake settings, so the app stores them and sends them to the Control Unit.
- The live throttle position is not available. "Throttle" therefore means the car's speed setting.
- The Control Unit reports the fuel level, pit lane status, start light state, and whether a pit lane adapter or lap counter is connected.
- The app must poll the Control Unit for the whole session. The Control Unit answers each poll with one notification: a waiting lap or section event, or its current status. The app must not rely on notifications arriving without a poll.
- Lap times are based on the Control Unit's millisecond timestamps.
- Controller addresses 0 to 5 are players, 6 is the autonomous car and 7 is the pace car.

### Test Track
The track available for testing is a Carrera Digital 132 track with a pit lane next to the Control Unit and 2 lane change sections. Lane change sections are not Check Lanes and do not report times, so this track has a single section. Section timing is tested with the simulated track.

Open questions about the hardware are listed in [Carrera Control Unit](docs/control-unit.md#to-verify-on-real-hardware).

## App Technology
- C# on .NET 10 with WPF, for Windows
- SQLite for storage
- A simulated track for development and testing without hardware

## Running the App
The .NET 10 SDK is required. Run this command in the repository folder:
```
dotnet run --project src/CarreraTimer.App
```
1. Create at least one track and player. Cars are optional.
2. Without a track, turn on **Use a simulated track** in the settings, or add `-- --simulate` to the command to use it for one run.
3. On the **Session** page, choose the track and mode, add the players and select **Go to timing**.
4. Select **Start**. In a race, this also runs the start lights.

Every button shows its hotkey. The function keys open the pages and run the actions of the current page. During a session, F1 starts and pauses, F2 ends the session, F3 runs it again and F4 goes back.

Press F11 to switch between full screen and window. To use a TV, leave full screen, move the window to the TV and press F11 again.

The data is stored in `%LOCALAPPDATA%\CarreraTimer`. Add `-- --data <folder>` to the command to use another folder.

In VS Code, **Terminal > Run Task** offers tasks to start the app and the track logger, each with or without the simulated track.

### Not Included Yet
- Import from a track builder
- False start detection
- Controlling the lap counter or Position Tower from the app

## Track Logger
The track logger is a console tool that records what a real Control Unit sends. It only sends version and poll requests, so it never changes car settings or starts a race.

1. Turn on the track with AppConnect plugged in, and close any other app that uses it.
2. Run this command in the repository folder:
   ```
   dotnet run --project src/CarreraTimer.TrackLogger
   ```
3. Drive some laps. Type a note such as `car 1 enters the pit lane` and press Enter to add it to the log.
4. Type `q` and press Enter to stop and show a summary.

Logs are saved in the `logs` folder. Add `-- --simulate` to the command to use a simulated track, or `-- --help` to see all options.

## Documentation
- [Architecture](docs/architecture.md): projects, data flow, design rules and open design points
- [Carrera Control Unit](docs/control-unit.md): Bluetooth connection, protocol and open hardware questions

Run the automated tests with `dotnet test`.
