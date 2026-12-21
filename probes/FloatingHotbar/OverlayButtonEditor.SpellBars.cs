using W=System.Windows;
using C=System.Windows.Controls;
namespace TeamBar;

internal partial class OverlayButtonEditor
{
    internal static W.Window CreateSpellBarPicker(FloatingTheme theme,string location,
        (SpellOverlayDefinition Bar,string? From)[] choices,Action<string> select)
    {
        var window=new OverlayButtonEditor(theme,"Add spell bar",360);
        window.Body.Children.Add(new C.TextBlock { Text=location,TextWrapping=W.TextWrapping.Wrap,Margin=new(0,0,0,10) });
        var search=new C.TextBox { ToolTip="Search saved spell bars" };NameControl(search,"Search saved spell bars");window.Body.Children.Add(search);
        var rows=new C.StackPanel();window.Body.Children.Add(Scroll(rows,300));
        void Filter()
        {
            rows.Children.Clear();
            foreach(var choice in choices.Where(c=>(c.Bar.EditorName+" "+c.Bar.CharacterPersona).Contains(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)))
            {
                var button=window.Button("Select "+choice.Bar.EditorName,()=>window.Commit(()=>select(choice.Bar.Id)));
                var label=new C.StackPanel();label.Children.Add(new C.TextBlock { Text=choice.Bar.EditorName,FontWeight=W.FontWeights.SemiBold,TextWrapping=W.TextWrapping.Wrap });
                label.Children.Add(new C.TextBlock { Text=choice.Bar.CharacterPersona+(choice.From is null?"":" · Move from "+choice.From),FontSize=11,Opacity=.75,TextWrapping=W.TextWrapping.Wrap });
                button.Content=label;button.HorizontalContentAlignment=W.HorizontalAlignment.Left;button.Margin=new(0,5,0,0);rows.Children.Add(button);
            }
            if(rows.Children.Count==0) rows.Children.Add(new C.TextBlock { Text=choices.Length==0?"Create a column in Action Docks with + Add column.":"No matching spell bars.",TextWrapping=W.TextWrapping.Wrap,Margin=new(0,10,0,10) });
        }
        search.TextChanged+=(_,_)=>Filter();Filter();window.ContentRendered+=(_,_)=>search.Focus();return window;
    }
}
