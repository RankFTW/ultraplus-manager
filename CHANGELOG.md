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

## Version 1.8.2
- Add Update UE4SS button to game screens and a batch update for all games in the settings screen

## Version 1.8.1
- Expand the configuration wizard functionality

## Version 1.8.0
- Add a Setup Wizard for guiding users to select presets
- Add a FAQ button to answer frequently asked questions which can be updated remotely 
- Fix permissions issue when UPM is installed in non-default Program Files location
- Scroll to the first changed setting when a preset is selected so people stop going "its not working"
- Expand add-ons by default and persist expansion state so people notice addons more easily

## Version 1.7.9
- Minor improvements to version handling and some number values in configuration

## Version 1.7.8
- Add a download progress dialogue for addons
- Prevent large downloads from timing out

## Version 1.7.7
- Fix issue with large zips
- Fix refresh games not reloading the update status in the game list

## Version 1.7.6
- Green dot in game list to indicate update available
- Make addon update button purple when update is available

## Version 1.7.5
- Separate setting descriptions and setting categories from the build so they can be updated on application launch without making a new version 
- Implement marker to override global setting descriptions from mods
- Fix a startup issue