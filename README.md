# Work Time Tracker
## About
A tool to help us be more productive.
This app is built for Windows and logs the user's activity by automatically detecing the active window at any given moment, and looks for mouse/keyboard presses (without logging them, of course). If the app did not detect any movement for a specified threshold (default is 5 minutes) it will go into Idle mode and will stop logging time until activity is resumed.
All the data is stored locally using SQLite at %LOCALUSER%\AppData\Local\WorkTimeTracker and is not encrypted at all (did not see the need for now, can be added later if needed).


This software comes AS-IS and I am not responsible for any mis-use. It is not secured or encrypted in any way so use it at your own risk.


This project is licensed under the Creative Commons Attribution-NonCommercial-NoDerivatives 4.0 License (CC BY-NC-ND 4.0); free to use, but modification, resale, or use without credit is not permitted.