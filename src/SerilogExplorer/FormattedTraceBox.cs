using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using SerilogExplorer.Core;

namespace SerilogExplorer;

/// <summary>Displays a selectable trace while leaving its bound source text untouched.</summary>
public sealed class FormattedTraceBox : RichTextBox
{
    /// <summary>Identifies the original message used to build the read-only presentation.</summary>
    public static readonly DependencyProperty SourceTextProperty = DependencyProperty.Register(
        nameof(SourceText), typeof(string), typeof(FormattedTraceBox),
        new FrameworkPropertyMetadata(null, (sender, _) => ((FormattedTraceBox)sender).RenderTrace()));

    /// <summary>Initializes a read-only monospace view with normal selection and copy commands.</summary>
    public FormattedTraceBox()
    {
        IsReadOnly = true;
        IsUndoEnabled = false;
        FontFamily = new FontFamily("Consolas");
        FontSize = 14;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        SetResourceReference(BackgroundProperty, "MaterialDesign.Brush.Background");
        SetResourceReference(ForegroundProperty, "MaterialDesign.Brush.Foreground");
        RenderTrace();
    }

    /// <summary>Gets or sets the original complete message; formatting never writes back to it.</summary>
    public string? SourceText
    {
        get => (string?)GetValue(SourceTextProperty);
        set => SetValue(SourceTextProperty, value);
    }

    private void RenderTrace()
    {
        var paragraph = new Paragraph { Margin = new Thickness(0) };
        foreach (TraceSegment segment in TraceFormatting.Format(SourceText))
        {
            var run = new Run(segment.Text) { FontWeight = segment.Bold ? FontWeights.Bold : FontWeights.Normal };
            if (segment.Role is { } role)
            {
                run.SetResourceReference(TextElement.ForegroundProperty, $"Reading{role}Brush");
            }
            paragraph.Inlines.Add(run);
        }
        // Retain the text container so existing UI Automation text providers observe selection changes.
        Document.PagePadding = new Thickness(8);
        Document.SetResourceReference(TextElement.ForegroundProperty, "MaterialDesign.Brush.Foreground");
        Document.Blocks.Clear();
        Document.Blocks.Add(paragraph);
    }
}
