using System.Windows;
using System.Windows.Markup;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>The dropdown's list, as XAML so it stays readable. Colors are the menu brushes every Cairo theme defines.</summary>
    internal static class ClipboardStyles
    {
        private const string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

  <!-- Nothing here takes focus: it stays in the search box, which moves the selection with the arrow keys. -->
  <Style x:Key='ChRowButton' TargetType='Button'>
    <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='Background' Value='Transparent' />
    <Setter Property='Focusable' Value='False' />
    <Setter Property='Width' Value='26' />
    <Setter Property='Height' Value='26' />
    <Setter Property='VerticalAlignment' Value='Center' />
    <Setter Property='Opacity' Value='0.6' />
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border Background='Transparent'>
            <Viewbox Width='14' Height='14'>
              <Path Width='24' Height='24' Data='{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}' Fill='{TemplateBinding Background}'
                    Stroke='{TemplateBinding Foreground}' StrokeThickness='2'
                    StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' />
            </Viewbox>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property='IsMouseOver' Value='True'>
        <Setter Property='Opacity' Value='1' />
      </Trigger>
    </Style.Triggers>
  </Style>

  <Style x:Key='ChItem' TargetType='ListBoxItem'>
    <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='Focusable' Value='False' />
    <Setter Property='Cursor' Value='Hand' />
    <Setter Property='AutomationProperties.Name' Value='{Binding Title}' />
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ListBoxItem'>
          <Border x:Name='b' Background='Transparent' BorderBrush='Transparent' BorderThickness='1' CornerRadius='6'
                  Padding='9,5,3,5' Margin='0,0,0,2' SnapsToDevicePixels='True'>
            <DockPanel>
              <Button x:Name='remove' DockPanel.Dock='Right' Style='{StaticResource ChRowButton}' ToolTip='Remove' Visibility='Hidden'
                      Tag='{Binding RemoveIcon}' AutomationProperties.AutomationId='ClipboardRemove' AutomationProperties.Name='Remove' />
              <Button x:Name='pin' DockPanel.Dock='Right' Style='{StaticResource ChRowButton}' ToolTip='{Binding PinLabel}' Visibility='Hidden'
                      Tag='{Binding PinIcon}' AutomationProperties.AutomationId='ClipboardPin' AutomationProperties.Name='{Binding PinLabel}' />
              <StackPanel VerticalAlignment='Center' Margin='0,0,6,0'>
                <Image x:Name='image' Source='{Binding Thumbnail}' MaxHeight='64' HorizontalAlignment='Left' Stretch='Uniform'
                       StretchDirection='DownOnly' Margin='0,2,0,3' />
                <TextBlock x:Name='title' Text='{Binding Title}' TextWrapping='Wrap' TextTrimming='CharacterEllipsis' MaxHeight='36' />
                <TextBlock Text='{Binding Detail}' FontSize='11' Opacity='0.65' TextTrimming='CharacterEllipsis' />
              </StackPanel>
            </DockPanel>
          </Border>
          <ControlTemplate.Triggers>
            <DataTrigger Binding='{Binding Thumbnail}' Value='{x:Null}'>
              <Setter TargetName='image' Property='Visibility' Value='Collapsed' />
            </DataTrigger>
            <DataTrigger Binding='{Binding IsImage}' Value='True'>
              <Setter TargetName='title' Property='Visibility' Value='Collapsed' />
            </DataTrigger>
            <DataTrigger Binding='{Binding IsPinned}' Value='True'>
              <Setter TargetName='pin' Property='Visibility' Value='Visible' />
              <Setter TargetName='pin' Property='Background' Value='{DynamicResource MenuItemForeground}' />
            </DataTrigger>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='b' Property='Background' Value='{DynamicResource MenuHeaderHoverBackground}' />
              <Setter TargetName='pin' Property='Visibility' Value='Visible' />
              <Setter TargetName='remove' Property='Visibility' Value='Visible' />
            </Trigger>
            <Trigger Property='IsSelected' Value='True'>
              <Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource MenuItemForeground}' />
              <Setter TargetName='pin' Property='Visibility' Value='Visible' />
              <Setter TargetName='remove' Property='Visibility' Value='Visible' />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";

        public static ResourceDictionary Create() => (ResourceDictionary)XamlReader.Parse(Xaml);
    }
}
