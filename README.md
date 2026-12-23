# WH-1000XM4 dla Windows

Nieoficjalna aplikacja Windows do sterowania słuchawkami Sony WH-1000XM4. Działa w zasobniku systemowym i łączy się ze słuchawkami bezpośrednio przez Bluetooth.

*Unofficial Windows tray app for controlling Sony WH-1000XM4 headphones. The interface is in Polish.*

> Projekt nie jest powiązany z firmą Sony. Korzysta z nieoficjalnie poznanego protokołu, więc aktualizacja oprogramowania słuchawek może zepsuć jego działanie. Używasz na własną odpowiedzialność.

<img src="docs/okno.png" width="320" alt="Okno aplikacji: tryby dźwięku, korektor, Clear Bass i Speak-to-Chat">

## Funkcje

- poziom baterii na ikonie w zasobniku
- redukcja hałasu, redukcja szumu wiatru, dźwięk otoczenia (poziom 1–20, skupienie na głosie)
- korektor: presety, pięć pasm i Clear Bass
- DSEE Extreme
- Speak-to-Chat: czułość, czas powrotu muzyki, skupienie na głosie
- automatyczne wyłączanie po zdjęciu słuchawek
- skróty globalne: `Ctrl+Alt+F9` redukcja hałasu, `Ctrl+Alt+F10` dźwięk otoczenia, `Ctrl+Alt+F11` wyłączone
- uruchamianie razem z Windows (menu pod prawym przyciskiem na ikonie)

## Pobieranie

Instalator (Windows x64) jest w [najnowszym wydaniu](https://github.com/pawel-swiecicki/wh1000/releases/latest): pobierz `Wh1000-<wersja>-setup.exe` i uruchom. Nie trzeba instalować .NET ani mieć uprawnień administratora, bo aplikacja instaluje się tylko dla bieżącego użytkownika. Instalator może od razu włączyć uruchamianie razem z Windows. Nowszą wersję instaluje się tak samo, na miejsce starej. Odinstalowanie jest w Ustawieniach, w Aplikacjach.

Plik nie jest podpisany cyfrowo, więc Windows może pokazać ostrzeżenie SmartScreen.

## Wymagania

- Windows 10 2004 lub nowszy (testowane tylko na Windows 11)
- słuchawki WH-1000XM4 sparowane z komputerem (testowane z firmware 2.6.0)

Inne modele nie są obsługiwane.

## Budowanie ze źródeł

Potrzebny jest [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/pawel-swiecicki/wh1000.git
cd wh1000
dotnet publish src/Wh1000.Tray -c Release --no-self-contained -o dist
.\dist\Wh1000Tray.exe
```

Instalator (Windows x64, bez potrzeby instalowania .NET) buduje skrypt poniżej. Potrzebny jest dodatkowo [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`). Wersję bierze z ostatniego tagu gita, a plik zapisuje w `dist-installer`.

```powershell
.\installer\build.ps1
```

Lewy przycisk na ikonie otwiera okno, prawy menu. Aplikacja łączy się, gdy słuchawki są połączone z komputerem.

## Wiersz poleceń

```powershell
dotnet run --project src/Wh1000.Cli -- status
```

| Komenda | Działanie |
|---|---|
| `status` | bateria, firmware i tryb dźwięku |
| `anc`, `wind`, `off` | redukcja hałasu, redukcja szumu wiatru, wyłączone |
| `ambient 12 --voice` | dźwięk otoczenia z poziomem i skupieniem na głosie |
| `eq`, `eq vocal` | pokaż korektor, wybierz preset |
| `eq set 3 -2 0 1 2 4` | Clear Bass i pięć pasm, od -10 do 10 |
| `dsee on`, `dsee off` | DSEE Extreme |
| `stc on`, `stc set high long --voice` | Speak-to-Chat |
| `poweroff removed`, `poweroff never` | automatyczne wyłączanie |
| `monitor` | zmiany na żywo |

Opcja `--verbose` pokazuje surowe wiadomości protokołu.

## Ograniczenia

- Kanał sterowania obsługuje na komputerze jeden program naraz, więc przed użyciem wiersza poleceń zakończ aplikację w zasobniku.
- Aplikacja Sony w telefonie może nie móc sterować słuchawkami w tym samym czasie. Pomaga „Wstrzymaj połączenie” w menu ikony.
- Edycja gotowego presetu korektora nadpisuje preset „Ręczny”. Tak działają same słuchawki.
- O kodeku (np. LDAC) decyduje Windows, aplikacja go nie zmienia.

## Budowa projektu

- `src/Wh1000.Core`: protokół i połączenie
- `src/Wh1000.Cli`: program konsolowy
- `src/Wh1000.Tray`: aplikacja w zasobniku (WPF)

## Podziękowania

Informacje o protokole pochodzą z projektu [Gadgetbridge](https://codeberg.org/Freeyourgadget/Gadgetbridge). Kod tej aplikacji powstał niezależnie.

## Licencja

[MIT](LICENSE)
