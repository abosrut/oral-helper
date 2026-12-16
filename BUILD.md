# Сборка и проверка

## Windows 11 x64

Готовый установщик находится в `releases/windows-x64`. Для его запуска средства разработки не нужны. Чтобы проверить файл в PowerShell из корня проекта, сравните результат с `SHA256SUMS` в той же папке.

```powershell
Get-FileHash .\releases\windows-x64\Setup.exe -Algorithm SHA256
```

Для сборки установите Visual Studio Build Tools с компилятором Roslyn и .NET Framework 4.8 Developer Pack. Запустите из корня репозитория в PowerShell.

```powershell
.\build.ps1
.\dist\GuiSmoke.exe
```

Скрипт запускает тесты конспекта, адресных обращений, истории и обработки звука. Он встраивает `dist/OralHelper.exe` в `dist/Setup.exe` и проверяет вложенный файл. Тест интерфейса требует графического сеанса. На GitHub можно вручную запустить **Actions → Windows x64 → Run workflow** и скачать артефакт сборки.

На Mac для сборки Windows-версии с Mono используйте `./build.sh`. При нестандартной установке задайте `NET48_REFS` с путём к каталогу эталонных сборок 4.8. Для обновления карточек и тестовых вопросов после изменения Swift-исходников запустите `python3 tools/export.py`.

### Зависимости

Установщик проверяет SHA-256 скачанных архивов и Whisper small. Ссылки и контрольные суммы зафиксированы в [Setup.cs](windows/Setup.cs). Загрузка [qwen3:4b](https://ollama.com/library/qwen3:4b) и проверка её слоёв выполняются через локальную Ollama.

- [whisper.cpp для Windows](https://github.com/ggml-org/whisper.cpp/releases/tag/v1.9.2) и [многоязычная Whisper small](https://huggingface.co/ggerganov/whisper.cpp/blob/main/ggml-small.bin)
- [Ollama для Windows x64](https://github.com/ollama/ollama/releases/tag/v0.40.22)
- [Пример захвата звука выбранного процесса через WASAPI от Microsoft](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/)

### Проверка на Windows

1. На чистой Windows 11 x64 установите программу и убедитесь, что мастер проверил обе модели и создал ярлыки. Повторно откройте помощник с ярлыка без интернета. Проверьте ввод вопроса в обычном режиме.
2. Выберите проигрыватель с речью и нажмите **Начать**. Убедитесь, что индикатор реагирует на него, а воспроизведение в другом процессе при паузе в первом не попадает в текст.
3. Проверьте обращение к имени из настроек и к другому человеку, затем Ctrl + Alt + J из другого окна. Нажмите **Стоп**. Повторите проверку с Zoom и наушниками.

## macOS 26 на Apple Silicon

Нужны Xcode Command Line Tools, Homebrew, whisper.cpp 1.9.x, ggml 1.x и Ollama. В отдельном окне запустите `ollama serve`, если локальный сервер остановлен.

```sh
brew install whisper.cpp ggml ollama
ollama pull qwen3:4b
./macos/build.sh
open "dist/Устный помощник.app"
```

Скрипт получает Whisper small и проверяет SHA-256. Для повторного использования файлов можно указать абсолютные пути в `WHISPER_MODEL`, `WHISPER_PREFIX` и `GGML_PREFIX`. Сборка подписывается локально. После пересборки macOS может повторно запросить доступ к системному звуку.
