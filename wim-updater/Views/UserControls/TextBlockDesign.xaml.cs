using System.Windows;


namespace wim_updater.Views.UserControls
{
    /// <summary>
    /// Interaction logic for TextBlockDesign.xaml
    /// </summary>
    public partial class TextBlockDesign
    {
        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        // Using a DependencyProperty as the backing store for Text.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register(nameof(Text), typeof(string), typeof(TextBlockDesign), new PropertyMetadata(string.Empty));


        public TextBlockDesign()
        {
            InitializeComponent();
        }
    }
}
