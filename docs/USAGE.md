# Pedal Curves – usage guide

**Pedal Curves** reads the pedals from any HID game controller, shapes each one with a
response curve and sends the result to the game through the **vJoy** virtual joystick. It is
a standalone app, independent of any wheel base or pedal vendor: use it for a pedal wired to an
analog input of a wheel base (for example an FFBeast `Rx` axis), for a DIY Arduino/STM32 load-cell
pedal that shows up as a USB joystick, or for any commercial pedal set.

## One-time setup

1. Install **vJoy** (version 2.1.9.1 or the compatible fork). Pedal Curves does not bundle it.
2. Open *Configure vJoy*, enable device **1** (or another number) and tick the axes you want
   (X, Y, Z, Rx, Ry, Rz, sliders). The default channel mapping is **brake → Y**, **throttle → X**; it can
   be changed per pedal on the page.
3. Restart Pedal Curves if it was open during the installation.

## Using the page

For each pedal (brake, throttle):

1. **Device / Axis** – choose the controller and the axis that moves with the pedal. Press the pedal:
   the *Raw* value and the status ("Receiving") show you picked the right one.
2. **Calibration** – release the pedal and press *Set released*, then press it fully and press *Set
   pressed*. Sensors that count downwards work too. *Invert* flips the result.
3. **Dead zones** – ignore the first/last part of the travel (0–40 %).
4. **Curve** – click a ready-made shape or drag the nine nodes in the editor (arrow keys work too).
   The dot shows the live pedal position on the curve. Save your own curves with *Save*; they are
   shared by both pedals.
5. Press **Start output** (or tick *Start output automatically when the app opens*). The processed axes now
   appear on the vJoy device.

## In the game

Bind the **vJoy** axes for brake and throttle and **unbind the original pedal axes**, otherwise the
game sees both the raw and the shaped pedal. If the game still reacts to the raw device you can hide
it from games with a tool such as HidHide (do not hide the wheel base itself if you use it for steering).

## Good to know

* Output is only active while Pedal Curves is running (minimising keeps it running). Closing it, stopping the output or unplugging the
  pedal sets the vJoy axis back to 0, so a pedal can never stay "pressed" in the game.
* The curve is applied on the PC, so it adds a very small delay (about one USB report interval).
* Everything is stored in `%LOCALAPPDATA%\PedalCurves\profile.json` (language in `settings.json` next to it).
* Controllers are matched by vendor/product id (and serial number when present), not by USB port, and
  are re-opened automatically after being replugged.
* The page lists controllers that describe themselves as a joystick, gamepad, multi-axis or simulation
  controller and report absolute axes.

## Assigning the axes in the game

Stop the output, clear the game's old bindings, press *assign*, then move only the matching axis in vJoy Feeder starting from 0 %. Start the output again afterwards.
