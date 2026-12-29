# All in Windows (AIW)

Настройка панели задач, виджеты и системные утилиты для **Windows 10 x64**. Требуется .NET Framework 4.8.

**[Скачать установщик MSI](https://github.com/Lorin33/All-in-Windows/releases/latest/download/WinTool-Setup.msi)** · [Переносной EXE](https://github.com/Lorin33/All-in-Windows/releases/latest/download/WinTool.exe) · [Все релизы](https://github.com/Lorin33/All-in-Windows/releases)

Ссылки ведут на последний опубликованный релиз. В ветке `main` находится версия **1.11.0**. Инструкция по сборке этой версии приведена ниже.

Переключайтесь между WinTool и GameTool с помощью стрелок рядом с логотипом AIW или сочетания **Ctrl + Пробел**.

## WinTool

Настройте панель задач и значки папок, управляйте плеером и следите за нагрузкой на компьютер, FPS и пингом.

![WinTool 1.11 — группировка значков, фон и прозрачность панели задач](docs/screenshots/taskbar.png)

## GameTool

В GameTool можно запустить таймер на время матча, открыть список задач или сделать снимок части экрана. Выберите один из двух островков.

- **«Утилиты»**. Откройте виджеты поверх других окон. Можно вывести часы, таймер или секундомер, закрепить заметку и видеть раскладку и нажатия клавиш. Для снимка нажмите «Выделить» и обведите нужную область.
- **«Игры»**. Здесь появится список поддерживаемых игр. Все утилиты уже работают без выбора игры.

![GameTool 1.11 — часы, заметки, индикатор клавиш и снимок области](docs/screenshots/game.png)

<details>
<summary>Посмотреть раздел «Игры»</summary>

![GameTool 1.11 — пустой список поддерживаемых игр](docs/screenshots/game-list.png)

</details>

## Установка

Выберите MSI для установки в профиль пользователя или запустите EXE без установки. Чтобы закрыть AIW и восстановить панель задач, выберите **«Выйти и вернуть панель»** в трее.

Для проверки загрузки сравните результат `Get-FileHash .\WinTool-Setup.msi -Algorithm SHA256` в PowerShell со строкой для этого файла в [SHA256SUMS.txt](https://github.com/Lorin33/All-in-Windows/releases/latest/download/SHA256SUMS.txt) из того же релиза. Для переносной версии укажите `WinTool.exe`. При несовпадении не запускайте файл. Windows может предупредить о неизвестном издателе.

Счётчик FPS использует внешний PresentMon и может запросить права администратора. В эксклюзивном полноэкранном режиме виджеты могут быть скрыты.

<details>
<summary>Сборка и тесты</summary>

Скачайте репозиторий целиком. Нужны .NET Framework 4.8 с WPF, WinMetadata, Windows Script Host и makecab. Откройте PowerShell в корне проекта.

```powershell
.\Build.cmd test
.\Build.cmd
```

Тесты открывают временные окна. Результат сборки — `build\WinTool.exe` и `build\WinTool.msi`. Перед изменениями прочитайте [правила разработки](AGENTS.md).

</details>

Lorin и tapokhd · [MIT](LICENSE) · [Лицензия PresentMon](PresentMon/LICENSE.txt) · [Сторонние компоненты](PresentMon/THIRD_PARTY.txt)
