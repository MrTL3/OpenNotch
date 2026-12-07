// SPDX-License-Identifier: MPL-2.0
using System.Windows.Controls;
using System.Windows.Input;

namespace OpenNotch.Widgets;

public partial class UtilitiesAiPageView : UserControl
{
    public UtilitiesAiPageView()
    {
        InitializeComponent();
    }

    public UtilitiesAiPageView(TodayProductivityViewModel viewModel) : this()
    {
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    }

    private void WeatherCityTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is TodayProductivityViewModel vm && vm.ApplyWeatherCityCommand.CanExecute(null))
        {
            vm.ApplyWeatherCityCommand.Execute(null);
            e.Handled = true;
        }
    }
}
