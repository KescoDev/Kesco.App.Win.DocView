# DocView.Simulation

Явный тестовый адаптер IArchiveReader, зависит только от Application и моделей.
Program выбирает SimulatedArchiveReader только по `--demo`. Один сотрудник,
две папки и 125 синтетических записей позволяют проверять страницы и пустую
папку без БД. Задержки принимают CancellationToken. IFolderWriter изменяет название
папки только в памяти экземпляра; после перезапуска исходные названия восстановятся.
Проверки переименования: FolderRenameTests и Test-DocViewFolderRename.ps1.

Это не симулятор production-авторизации, UDP или изображений. Ошибка SQL никогда
не включает его автоматически. Используется ArchiveTests и UI-сценарием
tools/Test-DocViewArchive.ps1; данные не содержат реальных документов/лиц.
