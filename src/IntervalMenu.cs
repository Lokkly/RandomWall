using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace RandomWall
{
    public partial class MainWindow
    {
        private void IntervalButtonKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Down || e.Key == Key.Up || e.Key == Key.F4 ||
                (e.Key == Key.System && e.SystemKey == Key.Down))
            {
                e.Handled = true;
                ChooseInterval(sender, e);
            }
        }

        private void ChooseInterval(object sender, RoutedEventArgs e)
        {
            // The template reserves 8 DIPs on each side for the shadow.
            var menu = new ContextMenu
            {
                Style = (Style)FindResource("IntervalMenu"),
                PlacementTarget = IntervalButton,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                HorizontalOffset = -8,
                MinWidth = IntervalButton.ActualWidth + 16,
                MaxHeight = SystemParameters.WorkArea.Height * 0.6
            };
            foreach (int minutes in Intervals)
            {
                var item = new MenuItem { Header = IntervalName(minutes), IsChecked = minutes == settings.Minutes };
                item.Click += delegate { SetInterval(minutes); };
                if (item.IsChecked)
                    menu.Opened += delegate { item.Focus(); item.BringIntoView(); };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }
    }
}
