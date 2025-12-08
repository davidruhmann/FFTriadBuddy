using System.Windows.Controls;
using System.Windows.Input;

namespace FFTriadBuddy.UI
{
    /// <summary>
    /// Interaction logic for PageScreenshot.xaml
    /// </summary>
    public partial class PageScreenshot : UserControl
    {
        public PageScreenshot()
        {
            InitializeComponent();
        }

        private void Border_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // 如果點擊的是 RadioButton，不觸發覆蓋窗口開關
            if (e.Source is RadioButton)
            {
                return;
            }
            
            var param = checkToggleOverlay.CommandParameter;
            if (checkToggleOverlay.Command.CanExecute(param))
            {
                checkToggleOverlay.Command.Execute(param);
            }
        }

        private void ListView_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var listView = e.Source as ListView;
            var pageVM = DataContext as PageScreenshotViewModel;

            if (pageVM.CommandBuildContextActions.CanExecute(listView.SelectedItem))
            {
                pageVM.CommandBuildContextActions.Execute(listView.SelectedItem);
            }
        }

        private void RadioPlayerBlue_OnClick(object sender, System.Windows.RoutedEventArgs e)
        {
            // 阻止事件冒泡，避免觸發 Border 的點擊事件
            e.Handled = true;
            if (DataContext is PageScreenshotViewModel viewModel)
            {
                viewModel.IsPlayerRed = false;
            }
        }

        private void RadioPlayerRed_OnClick(object sender, System.Windows.RoutedEventArgs e)
        {
            // 阻止事件冒泡，避免觸發 Border 的點擊事件
            e.Handled = true;
            if (DataContext is PageScreenshotViewModel viewModel)
            {
                viewModel.IsPlayerRed = true;
            }
        }
    }
}
