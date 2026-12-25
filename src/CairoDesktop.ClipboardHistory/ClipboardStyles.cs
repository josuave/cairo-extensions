using System.Windows;
using System.Windows.Markup;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>
    /// The dropdown's look, as XAML so it stays readable. Colors are the menu brushes every Cairo theme defines; the soft
    /// surfaces are the text color at low opacity, so they work on dark and light menus alike.
    /// </summary>
    internal static class ClipboardStyles
    {
        private const string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

  <!-- Slim, and in the theme's text color. -->
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='10' />
    <Setter Property='MinWidth' Value='10' />
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ScrollBar'>
          <Grid Background='Transparent'>
            <Track x:Name='PART_Track' IsDirectionReversed='True'>
              <Track.DecreaseRepeatButton>
                <RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False' />
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False' />
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb MinHeight='28'>
                  <Thumb.Template>
                    <ControlTemplate TargetType='Thumb'>
                      <Grid Background='Transparent'>
                        <Border x:Name='bar' CornerRadius='2.5' Width='5' HorizontalAlignment='Right' Background='{DynamicResource MenuItemForeground}' Opacity='0.3' />
                      </Grid>
                      <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                          <Setter TargetName='bar' Property='Opacity' Value='0.55' />
                        </Trigger>
                        <Trigger Property='IsDragging' Value='True'>
                          <Setter TargetName='bar' Property='Opacity' Value='0.7' />
                        </Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='ChSearch' TargetType='TextBox'>
    <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='CaretBrush' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='SelectionBrush' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TextBox'>
          <Grid Height='34'>
            <Border CornerRadius='8' Background='{DynamicResource MenuItemForeground}' Opacity='0.09' />
            <Border x:Name='edge' CornerRadius='8' BorderBrush='{DynamicResource MenuItemForeground}' BorderThickness='1' Opacity='0.15' />
            <Viewbox Width='15' Height='15' HorizontalAlignment='Left' Margin='11,0,0,0' Opacity='0.7' IsHitTestVisible='False'>
              <Path Width='24' Height='24' Data='M21 21l-4.3-4.3 M11 3a8 8 0 1 0 0 16a8 8 0 1 0 0-16Z' Stroke='{TemplateBinding Foreground}'
                    StrokeThickness='2.2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' />
            </Viewbox>
            <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center' Margin='33,0,10,0' />
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsKeyboardFocused' Value='True'>
              <Setter TargetName='edge' Property='Opacity' Value='0.45' />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Nothing here takes focus: it stays in the search box, which moves the selection with the arrow keys. -->
  <Style x:Key='ChFooterButton' TargetType='Button'>
    <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='Focusable' Value='False' />
    <Setter Property='Cursor' Value='Hand' />
    <Setter Property='Opacity' Value='0.75' />
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Grid Background='Transparent'>
            <Border x:Name='hover' CornerRadius='7' Background='{DynamicResource MenuItemForeground}' Opacity='0' />
            <ContentPresenter Margin='8,5' VerticalAlignment='Center' />
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='hover' Property='Opacity' Value='0.12' />
            </Trigger>
            <Trigger Property='IsPressed' Value='True'>
              <Setter TargetName='hover' Property='Opacity' Value='0.22' />
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property='IsMouseOver' Value='True'>
        <Setter Property='Opacity' Value='1' />
      </Trigger>
      <Trigger Property='IsEnabled' Value='False'>
        <Setter Property='Opacity' Value='0.35' />
      </Trigger>
    </Style.Triggers>
  </Style>

  <Style x:Key='ChRowButton' TargetType='Button'>
    <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
    <Setter Property='Background' Value='Transparent' />
    <Setter Property='Focusable' Value='False' />
    <Setter Property='Width' Value='26' />
    <Setter Property='Height' Value='26' />
    <Setter Property='VerticalAlignment' Value='Center' />
    <Setter Property='Opacity' Value='0.7' />
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Grid Background='Transparent'>
            <Border x:Name='hover' CornerRadius='13' Background='{DynamicResource MenuItemForeground}' Opacity='0' />
            <Viewbox Width='14' Height='14'>
              <Path Width='24' Height='24' Data='{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}' Fill='{TemplateBinding Background}'
                    Stroke='{TemplateBinding Foreground}' StrokeThickness='2'
                    StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' />
            </Viewbox>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='hover' Property='Opacity' Value='0.18' />
            </Trigger>
          </ControlTemplate.Triggers>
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
    <Setter Property='AutomationProperties.Name' Value='{Binding Title}' />
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ListBoxItem'>
          <StackPanel>
            <TextBlock x:Name='section' Text='{Binding Section}' FontSize='10' FontWeight='SemiBold' Opacity='0.55' Margin='4,10,0,5' IsHitTestVisible='False' />
            <Grid x:Name='row' Background='Transparent' Margin='0,0,0,3' Cursor='Hand'>
              <Border x:Name='tint' CornerRadius='9' Background='{DynamicResource MenuItemForeground}' Opacity='0' />
              <Border x:Name='fill' CornerRadius='9' Background='{DynamicResource MenuItemHoverGradient}' Visibility='Hidden' />
              <Border x:Name='edge' CornerRadius='9' BorderBrush='{DynamicResource MenuItemForeground}' BorderThickness='1' Opacity='0' />
              <DockPanel x:Name='body' Margin='8,6,5,6'>
                <Button x:Name='remove' DockPanel.Dock='Right' Style='{StaticResource ChRowButton}' ToolTip='Remove' Visibility='Hidden'
                        Tag='{Binding RemoveIcon}' AutomationProperties.AutomationId='ClipboardRemove' AutomationProperties.Name='Remove' />
                <Button x:Name='pin' DockPanel.Dock='Right' Style='{StaticResource ChRowButton}' ToolTip='{Binding PinLabel}' Visibility='Hidden'
                        Tag='{Binding PinIcon}' AutomationProperties.AutomationId='ClipboardPin' AutomationProperties.Name='{Binding PinLabel}' />
                <Grid x:Name='tile' DockPanel.Dock='Left' Width='34' Height='34' Margin='0,0,11,0' VerticalAlignment='Center'>
                  <Border CornerRadius='8' Background='{DynamicResource MenuItemForeground}' Opacity='0.12' />
                  <Border x:Name='swatch' CornerRadius='8' Background='{Binding Swatch}' />
                  <Border x:Name='swatchEdge' CornerRadius='8' BorderBrush='{DynamicResource MenuItemForeground}' BorderThickness='1' Opacity='0.35' Visibility='Collapsed' />
                  <Viewbox x:Name='icon' Width='17' Height='17'>
                    <Path Width='24' Height='24' Data='{Binding Icon}' Stroke='{DynamicResource MenuItemForeground}' StrokeThickness='2'
                          StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' />
                  </Viewbox>
                  <Image x:Name='shellIcon' Source='{Binding ShellIcon}' Width='22' Height='22' RenderOptions.BitmapScalingMode='HighQuality' />
                </Grid>
                <StackPanel VerticalAlignment='Center' Margin='0,0,6,0'>
                  <Border x:Name='image' CornerRadius='7' Width='{Binding ThumbnailWidth}' Height='{Binding ThumbnailHeight}' HorizontalAlignment='Left'
                          Background='{Binding ThumbnailBrush}' Margin='0,2,0,4' />
                  <TextBlock x:Name='title' Text='{Binding Display}' TextWrapping='Wrap' TextTrimming='CharacterEllipsis' MaxHeight='36' />
                  <TextBlock x:Name='detail' Text='{Binding Detail}' FontSize='11' Opacity='0.65' TextTrimming='CharacterEllipsis' Margin='0,1,0,0' />
                </StackPanel>
              </DockPanel>
            </Grid>
          </StackPanel>
          <ControlTemplate.Triggers>
            <DataTrigger Binding='{Binding Section}' Value='{x:Null}'>
              <Setter TargetName='section' Property='Visibility' Value='Collapsed' />
            </DataTrigger>
            <DataTrigger Binding='{Binding Swatch}' Value='{x:Null}'>
              <Setter TargetName='swatch' Property='Visibility' Value='Collapsed' />
            </DataTrigger>
            <DataTrigger Binding='{Binding IsColor}' Value='True'>
              <Setter TargetName='swatchEdge' Property='Visibility' Value='Visible' />
            </DataTrigger>
            <DataTrigger Binding='{Binding IsCode}' Value='True'>
              <Setter TargetName='title' Property='FontFamily' Value='Consolas' />
              <Setter TargetName='title' Property='FontSize' Value='12' />
            </DataTrigger>
            <!-- The newest copy gets more room. -->
            <DataTrigger Binding='{Binding IsHero}' Value='True'>
              <Setter TargetName='tint' Property='Opacity' Value='0.07' />
              <Setter TargetName='edge' Property='Opacity' Value='0.14' />
              <Setter TargetName='body' Property='Margin' Value='12,12,7,12' />
              <Setter TargetName='tile' Property='Width' Value='46' />
              <Setter TargetName='tile' Property='Height' Value='46' />
              <Setter TargetName='icon' Property='Width' Value='23' />
              <Setter TargetName='icon' Property='Height' Value='23' />
              <Setter TargetName='shellIcon' Property='Width' Value='32' />
              <Setter TargetName='shellIcon' Property='Height' Value='32' />
              <Setter TargetName='title' Property='FontSize' Value='15' />
              <Setter TargetName='title' Property='FontWeight' Value='SemiBold' />
              <Setter TargetName='title' Property='MaxHeight' Value='62' />
            </DataTrigger>
            <MultiDataTrigger>
              <MultiDataTrigger.Conditions>
                <Condition Binding='{Binding IsHero}' Value='True' />
                <Condition Binding='{Binding IsCode}' Value='True' />
              </MultiDataTrigger.Conditions>
              <Setter TargetName='tile' Property='Visibility' Value='Collapsed' />
              <Setter TargetName='title' Property='FontSize' Value='12' />
              <Setter TargetName='title' Property='FontWeight' Value='Normal' />
              <Setter TargetName='title' Property='TextWrapping' Value='NoWrap' />
              <Setter TargetName='title' Property='MaxHeight' Value='90' />
            </MultiDataTrigger>
            <DataTrigger Binding='{Binding IsImage}' Value='True'>
              <Setter TargetName='tile' Property='Visibility' Value='Collapsed' />
              <Setter TargetName='title' Property='Visibility' Value='Collapsed' />
            </DataTrigger>
            <DataTrigger Binding='{Binding ThumbnailBrush}' Value='{x:Null}'>
              <Setter TargetName='image' Property='Visibility' Value='Collapsed' />
            </DataTrigger>
            <DataTrigger Binding='{Binding IsPinned}' Value='True'>
              <Setter TargetName='pin' Property='Visibility' Value='Visible' />
              <Setter TargetName='pin' Property='Background' Value='{DynamicResource MenuItemForeground}' />
            </DataTrigger>
            <Trigger SourceName='row' Property='IsMouseOver' Value='True'>
              <Setter TargetName='tint' Property='Opacity' Value='0.13' />
              <Setter TargetName='pin' Property='Visibility' Value='Visible' />
              <Setter TargetName='remove' Property='Visibility' Value='Visible' />
            </Trigger>
            <Trigger Property='IsSelected' Value='True'>
              <Setter TargetName='fill' Property='Visibility' Value='Visible' />
              <Setter TargetName='edge' Property='Opacity' Value='0.35' />
              <Setter TargetName='detail' Property='Opacity' Value='0.9' />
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
