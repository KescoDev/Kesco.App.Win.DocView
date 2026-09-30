# DocView.Presentation.Core

Presentation state без зависимости от WPF. ArchiveViewModel управляет деревом,
списком, карточкой, страницами и состояниями busy/error; MainWindow вызывает её
методы и наблюдает INotifyPropertyChanged. Зависит от Application и его моделей.

LatestOperation отменяет предыдущий запрос и запрещает применять устаревший
результат. У навигации и карточки отдельные слоты, по одному активному вызову.
Вызывающая сторона владеет Task и UI context; DisposeAsync отменяет загрузки и
ожидает завершения. Дерево строится итеративно, без рекурсии по вложенным папкам.

Проверки переходов, отмены и конкуренции: ArchiveTests в DocView.Tests.
Полный UI-сценарий: tools/Test-DocViewArchive.ps1.
