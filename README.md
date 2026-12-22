# Pedal Curves

Standalone Windows app that gives your **throttle and brake pedals a custom response curve**, whatever hardware they are.
It reads the pedals from any USB game controller, applies calibration, dead zones and a 9-point curve, and sends the result to
the game through the **vJoy** virtual joystick.

Typical uses: a throttle wired to an analog input of a wheel base (e.g. an FFBeast `Rx` axis), a DIY Arduino/STM32
load-cell brake that appears as a USB joystick, or any commercial pedal set.

*Português: veja a seção "Em português" no fim.*

## Requirements

* Windows 10/11
* [vJoy](https://github.com/njz3/vJoy/) 2.1.9.1 (or the compatible fork), installed separately
* To build: .NET 10 SDK

## First-time setup

1. Install vJoy, open **Configure vJoy**, enable device **1** with at least the X and Y axes.
2. Start Pedal Curves. For each pedal choose the **Device** and **Axis**, press the pedal and check that *Raw* moves.
3. Calibrate (*Set released* / *Set pressed*), adjust dead zones, pick or draw a curve.
4. Press **Start output**.

Details: [docs/USAGE.md](docs/USAGE.md).

## Assigning the pedals in the game

Open the game's controls page **while Pedal Curves output is stopped**, then assign the pedal by moving the matching axis in
*vJoy Feeder* (start from 0 %), so the game picks the vJoy axis and not the physical pedal. Clear old bindings first. Then start
the output again. If the game keeps grabbing the physical pedal, hide that device with HidHide (allow `PedalCurves.exe`).

## Already used the "Pedal curves" page of Racing Hub?

On first start your profile is copied from `%LOCALAPPDATA%\RacingHub\axis-curves\profile.json` (only if no Pedal Curves profile
exists yet; nothing is deleted). Do not run both programs with output on at the same time: both write to vJoy device 1.

## Data locations

* Profile (calibration, curves, saved curves): `%LOCALAPPDATA%\PedalCurves\profile.json`
* Settings (language): `%LOCALAPPDATA%\PedalCurves\settings.json`

## Build and test

```
dotnet build PedalCurves.slnx -c Release
dotnet test -c Release
dotnet publish src\PedalCurves.App\PedalCurves.App.csproj -c Release -r win-x64 --self-contained true -o .\publish\PedalCurves
```


## License

MIT, see [LICENSE](LICENSE). Contains portions of **Racing Hub** (MIT, © Sava); see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Em português

App independente que aplica **curva de resposta no acelerador e no freio**, para qualquer hardware: lê os pedais de qualquer
controle USB, calibra, aplica zonas mortas e curva de 9 pontos e envia ao jogo pelo joystick virtual **vJoy**. Instale o vJoy,
habilite o dispositivo 1 (eixos X e Y), escolha o dispositivo/eixo de cada pedal, calibre, escolha a curva e clique em
**Iniciar saída**. No jogo, atribua os eixos do vJoy movendo o slider no vJoy Feeder (com a saída parada) e limpe as atribuições
antigas. O perfil do Racing Hub é importado automaticamente na primeira abertura. Idioma: seletor no canto superior direito.
