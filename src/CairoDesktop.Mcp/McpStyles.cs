using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;

namespace CairoDesktop.Mcp
{
    /// <summary>
    /// Extra look for the MCP windows on top of the shared ManagerStyles: a themed CheckBox, and a dark
    /// title bar when the Cairo theme is dark. Kept here so the shared styles file isn't touched.
    /// </summary>
    internal static class McpStyles
    {
        private const string CheckBoxXaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'>
  <Setter Property='Foreground' Value='{DynamicResource MenuItemForeground}' />
  <Setter Property='Cursor' Value='Hand' />
  <Setter Property='FocusVisualStyle' Value='{x:Null}' />
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='CheckBox'>
        <Grid Background='Transparent'>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width='Auto' />
            <ColumnDefinition Width='*' />
          </Grid.ColumnDefinitions>
          <Border x:Name='box' Width='16' Height='16' CornerRadius='4' BorderThickness='1.5' VerticalAlignment='Top' Margin='0,2,8,0'
                  BorderBrush='{DynamicResource MenuItemForeground}' Background='Transparent' Opacity='0.85' SnapsToDevicePixels='True'>
            <Path x:Name='mark' Data='M 3,8 L 6.5,11.5 L 13,4.5' Stroke='{DynamicResource MenuItemForeground}' StrokeThickness='2'
                  StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Visibility='Collapsed'
                  Margin='-1.5' />
          </Border>
          <ContentPresenter Grid.Column='1' VerticalAlignment='Center' RecognizesAccessKey='True' />
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='box' Property='Background' Value='{DynamicResource MenuTopBorderBrush}' />
            <Setter TargetName='box' Property='Opacity' Value='1' />
            <Setter TargetName='mark' Property='Visibility' Value='Visible' />
          </Trigger>
          <Trigger Property='IsMouseOver' Value='True'>
            <Setter TargetName='box' Property='Opacity' Value='1' />
            <Setter TargetName='box' Property='BorderThickness' Value='2' />
          </Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'>
            <Setter TargetName='box' Property='BorderThickness' Value='2' />
          </Trigger>
          <Trigger Property='IsEnabled' Value='False'>
            <Setter Property='Opacity' Value='0.45' />
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";

        /// <summary>Adds the themed CheckBox as the window's default CheckBox style and darkens the title bar.</summary>
        public static void Apply(Window window, bool dark)
        {
            try { window.Resources[typeof(System.Windows.Controls.CheckBox)] = (Style)XamlReader.Parse(CheckBoxXaml); }
            catch { /* fall back to the stock look */ }

            window.SourceInitialized += (s, e) => SetDarkTitleBar(window, dark);
        }

        private static void SetDarkTitleBar(Window window, bool dark)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                int on = dark ? 1 : 0;
                // DWMWA_USE_IMMERSIVE_DARK_MODE is 20 on Windows 10 20H1+ and 11, 19 on older Windows 10.
                if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));
            }
            catch { /* older Windows: keep the default title bar */ }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
