using System;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace PwaRename
{
    public static class ThemeManager
    {
        public static bool IsSystemDarkTheme()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                            return ((int)val) == 0;
                    }
                }
            }
            catch { }
            return false;
        }

        public static void ApplyTheme(ResourceDictionary resources, bool isDark)
        {
            if (isDark)
            {
                SetBrush(resources, "CanvasBg", "#16181D");
                SetBrush(resources, "SurfaceBg", "#1F2229");
                SetBrush(resources, "CardBg", "#242832");
                SetBrush(resources, "InputBg", "#1A1D24");
                SetBrush(resources, "HoverBg", "#2B303C");
                SetBrush(resources, "SelectedBg", "#1E2D45");
                SetBrush(resources, "BorderBrush", "#2F3542");
                SetBrush(resources, "BorderHoverBrush", "#454E61");
                SetBrush(resources, "AccentBrush", "#3B82F6");
                SetBrush(resources, "AccentHoverBrush", "#2563EB");
                SetBrush(resources, "AccentPressedBrush", "#1D4ED8");
                SetBrush(resources, "AccentSoftBg", "#1E3A5F");
                SetBrush(resources, "TextPrimary", "#F3F4F6");
                SetBrush(resources, "TextSecondary", "#9CA3AF");
                SetBrush(resources, "TextMuted", "#6B7280");
                SetBrush(resources, "EdgeBadgeBg", "#0F2F4A");
                SetBrush(resources, "EdgeBadgeFg", "#38BDF8");
                SetBrush(resources, "ChromeBadgeBg", "#103324");
                SetBrush(resources, "ChromeBadgeFg", "#34D399");
                SetBrush(resources, "SuccessBg", "#113322");
                SetBrush(resources, "SuccessFg", "#4ADE80");
                SetBrush(resources, "WarningBg", "#3B2B10");
                SetBrush(resources, "WarningFg", "#FBBF24");
                SetBrush(resources, "DangerFg", "#F87171");
                SetBrush(resources, "ScrollThumbBrush", "#3C4354");
            }
            else
            {
                SetBrush(resources, "CanvasBg", "#F5F7FA");
                SetBrush(resources, "SurfaceBg", "#FFFFFF");
                SetBrush(resources, "CardBg", "#FFFFFF");
                SetBrush(resources, "InputBg", "#F9FAFB");
                SetBrush(resources, "HoverBg", "#F1F5F9");
                SetBrush(resources, "SelectedBg", "#EFF6FF");
                SetBrush(resources, "BorderBrush", "#E5E7EB");
                SetBrush(resources, "BorderHoverBrush", "#CBD5E1");
                SetBrush(resources, "AccentBrush", "#2563EB");
                SetBrush(resources, "AccentHoverBrush", "#1D4ED8");
                SetBrush(resources, "AccentPressedBrush", "#1E40AF");
                SetBrush(resources, "AccentSoftBg", "#DBEAFE");
                SetBrush(resources, "TextPrimary", "#111827");
                SetBrush(resources, "TextSecondary", "#6B7280");
                SetBrush(resources, "TextMuted", "#9CA3AF");
                SetBrush(resources, "EdgeBadgeBg", "#E0F2FE");
                SetBrush(resources, "EdgeBadgeFg", "#0369A1");
                SetBrush(resources, "ChromeBadgeBg", "#DCFCE7");
                SetBrush(resources, "ChromeBadgeFg", "#15803D");
                SetBrush(resources, "SuccessBg", "#ECFDF5");
                SetBrush(resources, "SuccessFg", "#047857");
                SetBrush(resources, "WarningBg", "#FFFBEB");
                SetBrush(resources, "WarningFg", "#B45309");
                SetBrush(resources, "DangerFg", "#DC2626");
                SetBrush(resources, "ScrollThumbBrush", "#CBD5E1");
            }
        }

        private static void SetBrush(ResourceDictionary resources, string key, string hex)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[key] = brush;
        }

        public static ResourceDictionary BuildControlStyles()
        {
            const string xaml = @"
<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                    xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">

    <!-- Primary Accent Button -->
    <Style x:Key=""PrimaryButton"" TargetType=""Button"">
        <Setter Property=""Background"" Value=""{DynamicResource AccentBrush}""/>
        <Setter Property=""Foreground"" Value=""#FFFFFF""/>
        <Setter Property=""FontSize"" Value=""13""/>
        <Setter Property=""FontWeight"" Value=""SemiBold""/>
        <Setter Property=""Padding"" Value=""18,8""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""FocusVisualStyle"" Value=""{x:Null}""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" CornerRadius=""7"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""{DynamicResource AccentHoverBrush}""/>
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""{DynamicResource AccentPressedBrush}""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.45""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <!-- Secondary Subtle Button -->
    <Style x:Key=""SecondaryButton"" TargetType=""Button"">
        <Setter Property=""Background"" Value=""{DynamicResource SurfaceBg}""/>
        <Setter Property=""Foreground"" Value=""{DynamicResource TextPrimary}""/>
        <Setter Property=""BorderBrush"" Value=""{DynamicResource BorderBrush}""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""FontSize"" Value=""13""/>
        <Setter Property=""FontWeight"" Value=""Medium""/>
        <Setter Property=""Padding"" Value=""14,7""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""FocusVisualStyle"" Value=""{x:Null}""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""bd"" Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""7"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""{DynamicResource HoverBg}""/>
                            <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""{DynamicResource BorderHoverBrush}""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.42""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <!-- Ghost / Toolbar Icon Button -->
    <Style x:Key=""GhostButton"" TargetType=""Button"">
        <Setter Property=""Background"" Value=""Transparent""/>
        <Setter Property=""Foreground"" Value=""{DynamicResource TextSecondary}""/>
        <Setter Property=""FontSize"" Value=""12.5""/>
        <Setter Property=""Padding"" Value=""10,6""/>
        <Setter Property=""HorizontalContentAlignment"" Value=""Center""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""FocusVisualStyle"" Value=""{x:Null}""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""{TemplateBinding HorizontalContentAlignment}"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""{DynamicResource HoverBg}""/>
                            <Setter Property=""Foreground"" Value=""{DynamicResource TextPrimary}""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <!-- Filter Pill RadioButton -->
    <Style x:Key=""FilterPill"" TargetType=""RadioButton"">
        <Setter Property=""Background"" Value=""Transparent""/>
        <Setter Property=""Foreground"" Value=""{DynamicResource TextSecondary}""/>
        <Setter Property=""FontSize"" Value=""12""/>
        <Setter Property=""FontWeight"" Value=""Medium""/>
        <Setter Property=""Padding"" Value=""11,5""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""FocusVisualStyle"" Value=""{x:Null}""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""RadioButton"">
                    <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""{DynamicResource HoverBg}""/>
                        </Trigger>
                        <Trigger Property=""IsChecked"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""Background"" Value=""{DynamicResource AccentSoftBg}""/>
                            <Setter Property=""Foreground"" Value=""{DynamicResource AccentBrush}""/>
                            <Setter Property=""FontWeight"" Value=""SemiBold""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <!-- Modern Clean TextBox -->
    <Style x:Key=""ModernTextBox"" TargetType=""TextBox"">
        <Setter Property=""Background"" Value=""{DynamicResource InputBg}""/>
        <Setter Property=""Foreground"" Value=""{DynamicResource TextPrimary}""/>
        <Setter Property=""CaretBrush"" Value=""{DynamicResource TextPrimary}""/>
        <Setter Property=""BorderBrush"" Value=""{DynamicResource BorderBrush}""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""FontSize"" Value=""13.5""/>
        <Setter Property=""Padding"" Value=""10,7""/>
        <Setter Property=""VerticalContentAlignment"" Value=""Center""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""TextBox"">
                    <Border x:Name=""bd"" Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""7"">
                        <ScrollViewer x:Name=""PART_ContentHost"" Margin=""0"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""{DynamicResource BorderHoverBrush}""/>
                        </Trigger>
                        <Trigger Property=""IsKeyboardFocused"" Value=""True"">
                            <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""{DynamicResource AccentBrush}""/>
                            <Setter TargetName=""bd"" Property=""Background"" Value=""{DynamicResource SurfaceBg}""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <!-- Clean Slim ScrollBar -->
    <Style TargetType=""ScrollBar"">
        <Setter Property=""Width"" Value=""7""/>
        <Setter Property=""MinWidth"" Value=""7""/>
        <Setter Property=""Background"" Value=""Transparent""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ScrollBar"">
                    <Grid Background=""Transparent"">
                        <Track x:Name=""PART_Track"" IsDirectionReversed=""True"">
                            <Track.Thumb>
                                <Thumb>
                                    <Thumb.Template>
                                        <ControlTemplate TargetType=""Thumb"">
                                            <Border Background=""{DynamicResource ScrollThumbBrush}"" CornerRadius=""3.5"" Margin=""1,2""/>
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

    <!-- App List Item Container -->
    <Style x:Key=""AppListItemStyle"" TargetType=""ListBoxItem"">
        <Setter Property=""HorizontalContentAlignment"" Value=""Stretch""/>
        <Setter Property=""Padding"" Value=""0""/>
        <Setter Property=""Margin"" Value=""0,2""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""FocusVisualStyle"" Value=""{x:Null}""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ListBoxItem"">
                    <Border x:Name=""card"" Background=""Transparent"" CornerRadius=""8"" Padding=""8,8,10,8"">
                        <Grid>
                            <Border x:Name=""accentBar"" Width=""3"" Height=""22"" CornerRadius=""1.5""
                                    Background=""{DynamicResource AccentBrush}""
                                    HorizontalAlignment=""Left"" VerticalAlignment=""Center""
                                    Visibility=""Collapsed"" Margin=""-4,0,0,0""/>
                            <ContentPresenter Margin=""4,0,0,0""/>
                        </Grid>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""card"" Property=""Background"" Value=""{DynamicResource HoverBg}""/>
                        </Trigger>
                        <Trigger Property=""IsSelected"" Value=""True"">
                            <Setter TargetName=""card"" Property=""Background"" Value=""{DynamicResource SelectedBg}""/>
                            <Setter TargetName=""accentBar"" Property=""Visibility"" Value=""Visible""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

</ResourceDictionary>";

            return (ResourceDictionary)XamlReader.Parse(xaml);
        }
    }
}
