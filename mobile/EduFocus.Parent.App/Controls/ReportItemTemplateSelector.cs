using EduFocus.Parent.Core.Presentation;

namespace EduFocus.Parent.App.Controls;

public sealed class ReportItemTemplateSelector : DataTemplateSelector
{
    public DataTemplate? SectionHeaderTemplate { get; set; }

    public DataTemplate? DayTemplate { get; set; }

    public DataTemplate? SessionTemplate { get; set; }

    protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
        item switch
        {
            ReportDayItem => DayTemplate
                ?? throw new InvalidOperationException("DayTemplate must be configured."),
            RecentSessionItem => SessionTemplate
                ?? throw new InvalidOperationException("SessionTemplate must be configured."),
            ReportSectionHeaderItem => SectionHeaderTemplate
                ?? throw new InvalidOperationException("SectionHeaderTemplate must be configured."),
            _ => throw new ArgumentOutOfRangeException(
                nameof(item),
                item?.GetType().FullName,
                "Unsupported report list item type."),
        };
}
