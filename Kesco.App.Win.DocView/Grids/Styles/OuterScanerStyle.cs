using System;
using System.Windows.Forms;

namespace Kesco.App.Win.DocView.Grids.Styles
{
    /// <summary>
    /// Стиль для отображения списка сканов
    /// </summary>
    public class OuterScanerStyle : ScanerStyle
    {
        /// <summary>
        /// Конструктор стиля для отображения списка сканов
        /// </summary>
        /// <param name="grid"></param>
        protected OuterScanerStyle(DocGrid grid)
            : base(grid)
        {
            FriendlyName = AppEnvironment.StringResources.GetString("OuterScaner");

            // Свойства изображения
            _imagePropertiesItem = new MenuItem {Text = AppEnvironment.StringResources.GetString("Properties")};
            _imagePropertiesItem.Click += ImagePropertiesItem_Click;
        }

        /// <summary>
        /// Событие изменения файла зображения
        /// </summary>
        internal event Action FileChanged;

        #region Private fields
        private static OuterScanerStyle outerInstance;
        private static DocGrid outerGrid;

        /// <summary>
        /// Кнопка меню свойств изображения
        /// </summary>
        private readonly MenuItem _imagePropertiesItem; 
        #endregion

        public new static Style Instance(DocGrid grid)
        {
            if (outerInstance == null || outerGrid != grid)
            {
                outerInstance = new OuterScanerStyle(grid);
                outerGrid = grid;
            }

            return outerInstance;
        }

        public static void Clear()
        {
            outerGrid = null;
            outerInstance = null;
        }

        /// <summary>
        /// Создание конеткстного меню сетки
        /// </summary>
        /// <returns></returns>
        public override ContextMenu BuildContextMenu()
        {
            var contextMenu = new ContextMenu();

            if (grid.IsSingle)
                contextMenu.MenuItems.AddRange(new[] {_imagePropertiesItem});

            return contextMenu;
        }

        public override bool IsShownInSettings()
        {
            return true;
        }

        /// <summary>
        /// Обработчик нажатия кнопки меню свойств изображения
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ImagePropertiesItem_Click(object sender, EventArgs e)
        {
            AppEnvironment.CmdManager.Commands["DocProperties"].ExecuteIfEnabled();
        }
    }
}