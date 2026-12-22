using System.Windows;
using System.Windows.Markup;

namespace CairoDesktop.ManagerCommon
{
    /// <summary>
    /// The window's look, as XAML so it stays readable. Every color is a DynamicResource to a key that
    /// Cairo themes define (menu/search palette), so swapping in a theme's dictionary restyles the window.
    /// </summary>
    internal static class ManagerStyles
    {
        private const string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

  <Style x:Key='TmButton' TargetType='Button'>
    <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='Background' Value='Transparent' />
    <Setter Property='BorderBrush' Value='{DynamicResource MenuBorderBrush}' />
    <Setter Property='Padding' Value='12,5' />
    <Setter Property='Margin' Value='0,0,6,0' />
    <Setter Property='Cursor' Value='Hand' />
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                  BorderThickness='1' CornerRadius='6' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='b' Property='Background' Value='{DynamicResource MenuItemHoverGradient}' />
            </Trigger>
            <Trigger Property='IsPressed' Value='True'>
              <Setter TargetName='b' Property='Background' Value='{DynamicResource MenuHeaderPressedGradient}' />
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter Property='Opacity' Value='0.45' />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Accent fill plus an outline in the text color: monochrome themes (accent == background) stay readable. -->
  <Style x:Key='TmAccentButton' TargetType='Button' BasedOn='{StaticResource TmButton}'>
    <Setter Property='Background' Value='{DynamicResource MenuTopBorderBrush}' />
    <Setter Property='BorderBrush' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='FontWeight' Value='SemiBold' />
    <Setter Property='Padding' Value='16,6' />
  </Style>

  <Style x:Key='TmLinkButton' TargetType='Button' BasedOn='{StaticResource TmButton}'>
    <Setter Property='BorderBrush' Value='Transparent' />
    <Setter Property='Padding' Value='8,4' />
    <Setter Property='Margin' Value='0,0,2,0' />
    <Setter Property='Opacity' Value='0.8' />
  </Style>

  <Style x:Key='TmTextBox' TargetType='TextBox'>
    <Setter Property='Foreground' Value='{DynamicResource SearchResultText}' />
    <Setter Property='CaretBrush' Value='{DynamicResource SearchResultText}' />
    <Setter Property='Background' Value='{DynamicResource SearchResultBackground0}' />
    <Setter Property='BorderBrush' Value='{DynamicResource MenuBorderBrush}' />
    <Setter Property='Padding' Value='8,6' />
    <Setter Property='VerticalContentAlignment' Value='Center' />
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TextBox'>
          <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                  BorderThickness='1' CornerRadius='6' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>
            <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center' />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsKeyboardFocused' Value='True'>
              <Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource MenuTopBorderBrush}' />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='TmList' TargetType='ListBox'>
    <Setter Property='Background' Value='Transparent' />
    <Setter Property='BorderThickness' Value='0' />
    <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled' />
    <Setter Property='ItemContainerStyle'>
      <Setter.Value>
        <Style TargetType='ListBoxItem'>
          <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
          <Setter Property='Margin' Value='0,0,0,3' />
          <Setter Property='Cursor' Value='Hand' />
          <Setter Property='Template'>
            <Setter.Value>
              <ControlTemplate TargetType='ListBoxItem'>
                <Grid>
                  <Border x:Name='b' Background='Transparent' CornerRadius='6' Padding='10,7' SnapsToDevicePixels='True'>
                    <ContentPresenter />
                  </Border>
                  <!-- Selection outline in the text color, visible even when a theme's highlight matches its background. -->
                  <Border x:Name='sel' CornerRadius='6' BorderThickness='1' Opacity='0.55' Visibility='Collapsed'
                          BorderBrush='{DynamicResource MenuItemForeground}' IsHitTestVisible='False' />
                  <Border x:Name='bar' Width='3' Margin='0,7' HorizontalAlignment='Left' CornerRadius='1.5' Visibility='Collapsed'
                          Background='{DynamicResource MenuItemForeground}' IsHitTestVisible='False' />
                </Grid>
                <ControlTemplate.Triggers>
                  <Trigger Property='IsMouseOver' Value='True'>
                    <Setter TargetName='b' Property='Background' Value='{DynamicResource MenuHeaderHoverBackground}' />
                  </Trigger>
                  <Trigger Property='IsSelected' Value='True'>
                    <Setter TargetName='b' Property='Background' Value='{DynamicResource MenuItemHoverGradient}' />
                    <Setter TargetName='sel' Property='Visibility' Value='Visible' />
                    <Setter TargetName='bar' Property='Visibility' Value='Visible' />
                  </Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Dropdown: looks like TmButton when closed; the list opens in a popup drawn like a Cairo menu. -->
  <Style x:Key='TmComboBoxItem' TargetType='ComboBoxItem'>
    <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='Cursor' Value='Hand' />
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ComboBoxItem'>
          <Border x:Name='b' Background='Transparent' CornerRadius='4' Padding='10,5' Margin='2,1' SnapsToDevicePixels='True'>
            <ContentPresenter />
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsHighlighted' Value='True'>
              <Setter TargetName='b' Property='Background' Value='{DynamicResource MenuItemHoverGradient}' />
            </Trigger>
            <Trigger Property='IsSelected' Value='True'>
              <Setter Property='FontWeight' Value='SemiBold' />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='TmComboBox' TargetType='ComboBox'>
    <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='BorderBrush' Value='{DynamicResource MenuBorderBrush}' />
    <Setter Property='Background' Value='Transparent' />
    <Setter Property='Padding' Value='10,5,30,5' />
    <Setter Property='MinWidth' Value='110' />
    <Setter Property='Cursor' Value='Hand' />
    <Setter Property='ItemContainerStyle' Value='{StaticResource TmComboBoxItem}' />
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ComboBox'>
          <Grid>
            <ToggleButton x:Name='toggle' Focusable='False' ClickMode='Press'
                          IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
              <ToggleButton.Template>
                <ControlTemplate TargetType='ToggleButton'>
                  <Border x:Name='b' Background='Transparent' BorderBrush='{DynamicResource MenuBorderBrush}'
                          BorderThickness='1' CornerRadius='6' SnapsToDevicePixels='True'>
                    <Path x:Name='chevron' Data='M 0 0 L 4 4 L 8 0' Stroke='{DynamicResource MenuItemForeground}' StrokeThickness='1.5'
                          HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,1,10,0' Opacity='0.7' />
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                      <Setter TargetName='b' Property='Background' Value='{DynamicResource MenuItemHoverGradient}' />
                    </Trigger>
                    <Trigger Property='IsChecked' Value='True'>
                      <Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource MenuTopBorderBrush}' />
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible='False' Margin='{TemplateBinding Padding}' VerticalAlignment='Center'
                              HorizontalAlignment='Left' Content='{TemplateBinding SelectionBoxItem}'
                              ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' />
            <Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'
                   IsOpen='{TemplateBinding IsDropDownOpen}'>
              <Border Background='{DynamicResource MenuBackgroundGradient}' BorderBrush='{DynamicResource MenuBorderBrush}'
                      BorderThickness='1' CornerRadius='6' Padding='2,4' Margin='0,3,0,0' SnapsToDevicePixels='True'
                      MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}'
                      MaxHeight='{TemplateBinding MaxDropDownHeight}'>
                <ScrollViewer VerticalScrollBarVisibility='Auto'>
                  <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained' />
                </ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter Property='Opacity' Value='0.45' />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='TmSectionLabel' TargetType='TextBlock'>
    <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='Opacity' Value='0.6' />
    <Setter Property='FontSize' Value='11' />
    <Setter Property='FontWeight' Value='SemiBold' />
    <Setter Property='Margin' Value='2,0,0,8' />
  </Style>

  <DataTemplate x:Key='RepoTemplate'>
    <StackPanel>
      <TextBlock Text='{Binding Title}' FontWeight='SemiBold' TextTrimming='CharacterEllipsis' />
      <TextBlock Text='{Binding Detail}' FontSize='11' Opacity='0.65' TextTrimming='CharacterEllipsis' />
    </StackPanel>
  </DataTemplate>

  <DataTemplate x:Key='ThemeTemplate'>
    <Grid>
      <Grid.ColumnDefinitions>
        <ColumnDefinition Width='Auto' />
        <ColumnDefinition Width='*' />
        <ColumnDefinition Width='Auto' />
      </Grid.ColumnDefinitions>
      <Border Width='64' Height='26' CornerRadius='5' BorderThickness='1' BorderBrush='#40808080'
              Background='{Binding SwatchBase}' VerticalAlignment='Center' SnapsToDevicePixels='True'>
        <Grid Margin='1'>
          <Grid.RowDefinitions>
            <RowDefinition Height='8' />
            <RowDefinition Height='*' />
          </Grid.RowDefinitions>
          <Rectangle Fill='{Binding SwatchBar}' />
          <Rectangle Grid.Row='1' Fill='{Binding SwatchBody}' />
          <StackPanel Grid.Row='1' Orientation='Horizontal' HorizontalAlignment='Center' VerticalAlignment='Center'>
            <Ellipse Width='8' Height='8' Margin='2,0' Fill='{Binding SwatchAccent}' />
            <Ellipse Width='8' Height='8' Margin='2,0' Fill='{Binding SwatchSelect}' />
            <Ellipse Width='8' Height='8' Margin='2,0' Fill='{Binding SwatchText}' />
          </StackPanel>
        </Grid>
      </Border>
      <StackPanel Grid.Column='1' Margin='12,0,8,0' VerticalAlignment='Center'>
        <TextBlock Text='{Binding Name}' FontWeight='SemiBold' TextTrimming='CharacterEllipsis' />
        <TextBlock Text='{Binding Source}' FontSize='11' Opacity='0.65' TextTrimming='CharacterEllipsis' />
      </StackPanel>
      <Border Grid.Column='2' CornerRadius='9' Padding='8,2' VerticalAlignment='Center'
              Background='{DynamicResource MenuTopBorderBrush}' Visibility='{Binding CurrentVisibility}'>
        <TextBlock Text='current' FontSize='11' FontWeight='SemiBold' />
      </Border>
    </Grid>
  </DataTemplate>

  <DataTemplate x:Key='ExtensionTemplate'>
    <Grid>
      <Grid.ColumnDefinitions>
        <ColumnDefinition Width='Auto' />
        <ColumnDefinition Width='*' />
        <ColumnDefinition Width='Auto' />
      </Grid.ColumnDefinitions>
      <Border Width='34' Height='34' CornerRadius='8' VerticalAlignment='Center'
              Background='{DynamicResource MenuTopBorderBrush}' BorderThickness='1' BorderBrush='#30FFFFFF'>
        <TextBlock Text='{Binding Initial}' FontSize='16' FontWeight='SemiBold'
                   HorizontalAlignment='Center' VerticalAlignment='Center' />
      </Border>
      <StackPanel Grid.Column='1' Margin='12,0,8,0' VerticalAlignment='Center'>
        <TextBlock Text='{Binding Title}' FontWeight='SemiBold' TextTrimming='CharacterEllipsis' />
        <TextBlock Text='{Binding Detail}' FontSize='11' Opacity='0.65' TextTrimming='CharacterEllipsis' />
      </StackPanel>
      <Border Grid.Column='2' CornerRadius='9' Padding='8,2' VerticalAlignment='Center' BorderThickness='1'
              BorderBrush='{DynamicResource MenuItemForeground}' Visibility='{Binding BadgeVisibility}'>
        <TextBlock Text='{Binding Badge}' FontSize='11' FontWeight='SemiBold' />
      </Border>
    </Grid>
  </DataTemplate>
</ResourceDictionary>";

        public static ResourceDictionary Create() => (ResourceDictionary)XamlReader.Parse(Xaml);
    }
}
