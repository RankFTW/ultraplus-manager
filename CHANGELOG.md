## Version 2.0.0
- New capability to add unsupported UE4/UE5 games and install generic U+

## Version 1.9.10
- Make status check independent of UPM being focused so users are not misled
- Status check more efficient and reports errors if unable to read status

## Version 1.9.9
- Add preset saving system with description
- Couple minor visual tweaks

## Version 1.9.8
- Tell users to install ultimate ASI loader if they dont have it and are trying to use ASI addons

## Version 1.9.7
- Fix issue with copying log

## Version 1.9.6
- Make sure users don't lose config files when there is an installation error

## Version 1.9.5
- Hopefully improve wrong game detection for simple game names
- Implement a mechanism to scream at users for not having mod enabler installed in specified games

## Version 1.9.4
- More UI cleanup
- Allow the sidebar to scale depending on width a little bit
- Hopefully fix detecting duplicate games from things like digital extras

## Version 1.9.3
- More UI cleanup and reorganization of addons section and the game header

## Version 1.9.2
- Adjust compact view and a bit more UI cleanup
- Force default everyone to full view with compact as an opt in
- Overhaul setting names and descriptions - users can opt out of friendly setting names if desired
- Refactor game detection and path logic

## Version 1.9.1
- Make loading window handle users sitting over 100 feet away from their TV with windows at 300% scale
- Improve config header button minimization when width is narrow
- Save games list sidebar state
- Add additional presets to wizard

## Version 1.9.0
- Added compact layout to minimize empty space and reduce scrolling (new default)
- Added category collapse/expand and jump to category
- Added search bar
- Added sticky config header (stays visible when scrolling)
- Added more options to Show... menu
- Moved preset sharing and screenshot to a new Share button
- Added explicit buttons for full and compact screenshots under Share
- Made compact screenshots have a maximum height and split into multiple columns
- Optimized game header layout 
- Moved expand/collapse sidebar button
- Remember last selected game
- Handle UObjectCacheMod when "I manage my own UE4SS..." is selected
- Make addon expand/collapse consistent
- Manage version of mods without UE4SS via the internal install manifest
- If EnableKeybinds is not selected, don't show keybinds for settings
- Alias "uplus_defaults" preset to "uplus_recommended"
- Update the "update available" status in the games list immediately upon updating U+ to the latest version
- If a game has no external configuration available, display a message stating so
- If a game has UE4SS and is running but U+ is not detected, status text now displays "Running - U+ not detected" instead of "Running" to prevent confusion

## Version 1.8.4
- Handle ASI addons

## Version 1.8.3
- Urgent fix to handle removal of old invalid UE4SS signatures