## Faster Runeshape searches and steadier Sand tracking

- Closing or scrolling **Runeshape Combinations** now clears prices and cancels pending searches, even if the overlay misses the input.
- Fixed missing rows where dark lettering split the parchment during recognition. Clipped rows stay excluded.
- Cached estimates appear first. One listing search can now price two rows for the same gem when at least three different sellers match the exact level. The overlay calculates each estimate separately.
- The first two searches can start 2.2 seconds apart. **Waiting** counts down during pauses. Existing trade request ceilings and server cooldowns still apply.
- The **Sand timer** continues through brief icon or digit dropouts and clears when the game shows **0:00**.

Includes the Debug Log, configurable scan and verify keys, and stash dismissal from v1.3.0. [Read the guide](https://github.com/PyNoki/Poe2-Overlay/blob/v1.3.1/docs/Guide.md).
