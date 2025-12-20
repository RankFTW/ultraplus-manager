@echo off
set /p version="Enter version (e.g., 1.0.1): "

echo Creating release v%version%...
gh release create v%version% --title "Release v%version%" --notes "Release v%version%" --generate-notes

echo Release created and will trigger sync workflow.
pause