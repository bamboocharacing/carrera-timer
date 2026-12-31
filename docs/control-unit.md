# Carrera Control Unit

This document describes how Carrera Timer communicates with the Carrera Digital 124/132 Control Unit (CU) through AppConnect.

Carrera does not publish the protocol. The information comes from the source code and tests of [carreralib](https://github.com/tkem/carreralib) (version 2.0.0, MIT license). Nothing here has been checked against our own track yet. Open points are listed under [To verify](#to-verify-on-real-hardware).

## Key facts
- The CU only answers requests, so the app must poll it for the whole session.
- Lap timing happens in the CU, which timestamps each crossing in milliseconds. Bluetooth delay does not affect lap times.
- Only crossings registered by the CU count as laps.
- Speed and brake settings can be written, but there is no known way to read them.
- The live throttle position is not available.

## Bluetooth connection

| Item | Value |
|---|---|
| Device name | `Control_Unit` |
| Service | `39df7777-b1b4-b90b-57f1-7144ae4e4a6a` |
| Write characteristic (requests) | `39df8888-b1b4-b90b-57f1-7144ae4e4a6a` |
| Notify characteristic (answers) | `39df9999-b1b4-b90b-57f1-7144ae4e4a6a` |

To connect, find the device, enable notifications on the notify characteristic, then send requests to the write characteristic.

## Polling
The app sends `?` and the CU answers with one notification:
- a **timer event**, if a car has passed a sensor and the event is still waiting
- otherwise the current **status**

Rules for the app:
- Poll again immediately after a timer event, because more may be waiting. After a status, a short pause is fine. The track logger waits 20 ms.
- Do not discard a timer event. There is no known way to request it again.
- The same timer event can arrive more than once. The carreralib demo app skips repeats to avoid counting duplicate laps. `ControlUnitClient` marks them with `IsRepeat`.
- Send one request at a time and wait for its answer.

carreralib does not state that the CU stays silent without polling, but it never expects a notification without a request.

## Frame format
All frames are ASCII text. Each group of 4 bits (nibble) is sent as one character: `0x30` + value. The values 0 to 15 are therefore `0 1 2 3 4 5 6 7 8 9 : ; < = > ?`.

| Type | Characters | Encoding |
|---|---|---|
| Nibble | 1 | Value 0 to 15 |
| Byte | 2 | Low nibble first |
| 32-bit number | 8 | Most significant byte first, but the low nibble of each byte first |
| Checksum | 1 | Sum of all characters after the command letter, modulo 16 |

**Bluetooth difference:** answers to `?` and `0` arrive without the command letter and end with `$`. `FrameCodec.NormalizeNotification` restores the letter: `0` for a 6-byte notification, otherwise `?`. The tables below show frames after this step.

## Answers

### Version
Request `0`. The answer is `0`, 4 version characters and a checksum. Example: `05321;` is version 5321.

### Timer event

| Position | Content |
|---|---|
| 0 | `?` |
| 1 | Controller address + 1 (nibble) |
| 2-9 | Timestamp in milliseconds (32-bit) |
| 10 | Sector (nibble): 1 = finish line, 2 or 3 = Check Lane |
| 11 | Checksum |

Example: `?2003037?>1=` is address 1 (controller 2), timestamp 226287, finish line.

A lap time is the difference between two finish line timestamps of the same car.

### Status

| Position | Content |
|---|---|
| 0-1 | `?:` |
| 2-9 | Fuel level for each of the 8 addresses (nibble, 0 to 15) |
| 10 | Start light (nibble) |
| 11 | Mode flags (nibble) |
| 12-13 | Pit lane flags (byte), bit 0 = address 0 |
| 14 | Number of drivers to display, 6 or 8 (nibble) |
| 15-16 | Two characters of unknown meaning, only sent by newer firmware |
| 15 or 17 | Checksum |

Example: `?:>>>>>>0006008<` means fuel 14 for addresses 0 to 5, start light 0, modes 6 (real fuel and pit lane), nobody in the pit lane, 8 drivers.

**Mode flags**

| Value | Meaning |
|---|---|
| 1 | Fuel mode is on |
| 2 | Real fuel mode is on |
| 4 | Pit lane adapter is connected |
| 8 | Lap counter is connected |

**Start light values.** carreralib only documents the range 0 to 9. The meanings below come from how its demo app draws the lights:

| Value | Shown as |
|---|---|
| 0 | No lights |
| 1 | All 5 lights on |
| 2 to 6 | 1 to 5 lights on |
| 7 | No lights |
| 8, 9 | All 5 lights on |

In the carreralib example, pressing START changes the value from 0 to 1, and pressing it again leads to the race start.

## Controller addresses

| Address | Used by |
|---|---|
| 0 to 5 | Controllers 1 to 6 (players) |
| 6 | Autonomous car |
| 7 | Pace car |

## Commands
The app uses START/ENTER, timer reset, speed, brake and fuel. It does not use the others. The examples were calculated from the carreralib encoding.

The app expects this behavior, which has not been checked on real hardware:
- Pressing START with the lights off turns on all lights (value 1) and stops the cars. Pressing it again starts the countdown.
- The countdown shows values from 2 to 6. The change to 0 or 7 is the green light.
- Pressing START while the cars are driving pauses the race.
- The answer to a command starts with the letter of the command.

### Control commands

| Command | Format | Example |
|---|---|---|
| Press a button | `T`, button (nibble), checksum | `T22` presses START/ENTER |
| Reset the timer | `=`, 1, 0, checksum | `=101` |
| Ignore controllers | `:`, address mask (byte), checksum | `:101` ignores controller 1 |

| Button | ID |
|---|---|
| PACE CAR/ESC | 1 |
| START/ENTER | 2 |
| SPEED | 5 |
| BRAKE | 6 |
| FUEL | 7 |
| CODE | 8 |

### Settings
Settings use the format `J`, code (byte), value (nibble), repeat count (nibble), checksum. The code is `word + 32 × address`.

| Setting | Word | Value | Repeat | Example |
|---|---|---|---|---|
| Speed | 0 | 0 to 15 | 2 | `J00?21`: controller 1, speed 15 |
| Brake | 1 | 0 to 15 | 2 | `J1082;`: controller 1, brake 8 |
| Fuel | 2 | 0 to 15 | 2 | `J22?25`: controller 2, fuel 15 |
| Position Tower: position | 6 | 1 to 8 | 1 | `J6:415`: controller 6, position 4 |
| Position Tower: clear | 6 (address 0) | 9 | 1 | `J60910` |
| Position Tower: lap, high nibble | 17 (address 7) | 0 to 15 | 1 | `J1?112`: high nibble 1 |
| Position Tower: lap, low nibble | 18 (address 7) | 0 to 15 | 1 | `J2?214`: low nibble 2 |

### Firmware update
carreralib also supports firmware updates with the commands `G`, `E` and `F`. Carrera Timer must never send them, because a failed update can damage the CU.

## To verify on real hardware
The [track logger](../README.md#track-logger) can help with the first group.

**By logging**
- Whether driving through the pit lane is reported as a completed lap (for information only, as the app follows the CU either way)
- When exactly the pit lane flag turns on and off
- Whether the 2 lane change sections of the test track report any times
- How fuel levels change, and what happens when a car runs out of fuel
- Which start light values appear during the start sequence, and which one marks the green light
- How often timer events are repeated
- What the two extra status characters mean, if this CU sends them

**By other tests**
- Whether fuel levels are reported without a pit lane adapter. A comment in carreralib says they read zero.
- How the fuel mode is selected, and whether the app can change it
- Whether speed and brake settings survive a restart of the CU
- Whether resetting the timer sets the timestamp to zero
- How many timer events the CU keeps if polling is interrupted
