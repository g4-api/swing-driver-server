# Swing Inspector

The Swing Inspector (`Swing.DriverServer.Inspector`) shows the controls of a Java Swing application, suggests locators
for them and runs actions on them. It uses the same code as the driver, so what works here also works over WebDriver.

It works in two ways:

1. **Without a driver:** choose a Swing application on this computer and press **Inspect**.
2. **Through a driver:** use **Create session**, like in Appium Inspector. The application can be on another computer.

## Requirements

1. The inspector starts without Java and without a driver.
2. Inspecting an application on this computer needs the same Windows user as the application. When the application
   runs as administrator, start the inspector as administrator too.
3. The inspector loads an agent into the application only after you press **Inspect**. Listing the applications
   changes nothing in them. The agent stays in the application until the application ends.
4. The releases can also inspect 32-bit applications. Your own build needs `-JdkPathX86`, or a 32-bit Java in
   `SwingAgent:AttachRuntimeX86` in `appsettings.json`.

## Start

1. Build the agent once, then start the inspector.

    ```powershell
    .\scripts\Build-SwingAgent.ps1
    dotnet run --project src\Swing.DriverServer.Inspector
    ```

2. Choose the application at **Application** and press **Inspect**. The button next to the list reads it again.
3. Hover over a control. It gets a frame, and the inspector shows it in the tree.
4. Press Shift+F5 to pause. The selection now stays, and the **Locators** tab shows the suggestions.

The [simulator](simulator.md) is a good first application.

## Window

| Area | Content |
| --- | --- |
| Top | The switches Highlighter and Follow focus, and Pause or Resume |
| Left | The application, the open sources, Create session, Disconnect and the tree |
| Middle | Driver sessions only: a screenshot. Hover or click to select a control |
| Right | The type, the name and the path of the control, and four tabs |
| Bottom | The last action or the last error |

The four tabs are:

1. **Properties:** the attributes that locators can use. **Show all** adds the less usual ones. The text of a password
   field is never shown.
2. **Locators:** suggestions, and a test for a locator of your own that frames every match.
3. **Actions:** what the driver can do with this control, such as Click, Type text or Expand.
4. **Advanced:** keys, menu items, the window, and [properties and methods](controls.md) that the driver allows.

An action changes the real application, and runs only when you press its button.

## Locators

1. The driver searches for every suggestion at once. The result is **unique** or the number of matches.
2. The name that the developer gave the control comes first, then its text, label and tooltip, and its path last.
3. A cell also names its column, and an entry also names its table or list.
4. Names that Java makes up, such as `frame0`, are not suggested. They change with the order the windows open in.
5. Suggestions appear while the inspection is paused, or after a selection in the tree or in the screenshot.

## Driver sessions

1. Enter the address of the driver, by default `http://localhost:5557/wd/hub`.
2. Fill in the form, or edit the JSON. Both show the same settings, and settings without a field stay in the JSON.
3. Start an application with **Application**, or attach to a running one with its process, main class or window title.
4. To use the settings again, save them under a name. They are stored in
   `%APPDATA%\G4\SwingInspector\capability-sets.json`.
5. Press **Create session**. To join a session that another program created, use **Attach to open session**.

**Disconnect** and closing the inspector end only the sessions that the inspector created.

## Keyboard shortcuts

The shortcuts work while the application has the focus. When another program already uses one of them, the title of the
inspector says so.

| Shortcut | Action |
| --- | --- |
| Shift+F5 | Pause or resume |
| Ctrl+Shift+F5 | Previous sibling |
| Ctrl+Shift+F6 | Parent |
| Ctrl+Shift+F7 | First child |
| Ctrl+Shift+F8 | Next sibling |
| Ctrl+Shift+F9 | Last child |

## Limits

1. The frame on the desktop appears for applications on this computer only. For a driver on another computer, use the
   screenshot.
2. The frame was checked on a screen with 100% scaling. Other scaling is calculated and covered by unit tests only.
3. JavaFX and browser panels inside a Swing window appear as one control.
