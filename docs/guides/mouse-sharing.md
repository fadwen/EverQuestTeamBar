# Share mouse input

Open **Pass-throughs → Mouse Sharing**, check the characters that should send and receive input, and turn on **Enable mouse sharing**. Mouse sharing is off by default. It uses the existing sender connection and requires Screen Detection and at least two connected characters. Its character selection is independent of Keys and applies across personas.

Record **Toggle mouse sharing** to control it from the keyboard. **Link Keys and Mouse Sharing** keeps both enabled switches together; either shortcut controls both. Assigning the same shortcut links them automatically, and one press runs just one toggle. Change or clear one shortcut before unlinking. Linking differing states turns both off. **Allow toggle even when chat is active** is one shared preference for both shortcuts.

While a previously connected Live EQ window is zoning, either configured toggle can still change its setting with Screen Detection enabled. Linked switches stay together. Sharing waits for a ready sender and fresh input after reconnection. A mouse-sharing startup or input error also disables both channels when linked; a temporary wait for a sender connection does not change the saved switches.

Left/right clicks and held drags in the active included EQ window are mirrored to the other included windows. **Show a cursor in receiving windows** displays the position acknowledged by each receiver. Your desktop cursor and foreground window stay on the source. The click used to activate a new source is not shared.

Use the Mouse Sharing switch or your configured shortcut to turn sharing off. Close the isolated mouse tester before using this feature.

Positions scale proportionally between the actual game client areas. Arrange equivalent UI positions yourself. Relative camera movement follows mouse-device movement; different in-game sensitivities can produce different results. Mouse wheel and middle/side buttons are not shared. Scaled screen-preview thumbnails are not mouse-sharing sources; use an actual EQ window.

Changing focus, moving/resizing/minimizing a game window, or losing its sender connection ends the current gesture. Release held buttons before starting again. Team Bar resumes when the saved included characters reconnect. A missing release, stale queue or expired input heartbeat cancels delivery instead of replaying old presses later.

Mouse sharing is independent of keyboard pass-through unless you link their switches. It shares clicks in game UI and chat areas as well as gameplay. Turn it off when you want to interact with only one character. The enabled setting, cursor preference and character choices are remembered for the next Team Bar launch.

Local session logs include mouse delivery, queue and cancellation counters. They do not include mouse-coordinate paths or keyboard text.
