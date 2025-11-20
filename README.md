# Work Time Tracker
## About
A tool to help us be more productive.
This app is built for Windows and logs the user's activity by automatically detecing the active window at any given moment, and looks for mouse/keyboard presses (without logging them, of course). If the app did not detect any movement for a specified threshold (default is 5 minutes) it will go into Idle mode and will stop logging time until activity is resumed.
All the data is stored locally using SQLite at %LOCALUSER%\AppData\Local\WorkTimeTracker and is not encrypted at all (did not see the need for now, can be added later if needed).