## Repeated loot filter edits

- **Apply & reload** now waits for PoE2 to take focus before closing the editor. This fixes a cancellation that could leave a second edit saved on disk while the game still showed the previous rule.
- A brief clipboard read while PoE2 pastes the command no longer cancels the reload. Switching apps, typing or changing the clipboard during the command still stops it.
- Successful reload requests return quietly to the game. If the game cannot take focus, the editor shows guidance and lets you retry without making another change.

Keep game chat closed when you click **Apply & reload**. Each click sends at most one command.
