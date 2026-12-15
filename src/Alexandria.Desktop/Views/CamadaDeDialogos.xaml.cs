using System.Windows.Controls;

namespace Alexandria.Desktop.Views;

/// <summary>A camada de diálogos da janela principal (véu + cartão), acima da Estante e do Leitor. Só apresentação.</summary>
public partial class CamadaDeDialogos : UserControl
{
    public CamadaDeDialogos() => InitializeComponent();

    /// <summary>O véu (para os testes).</summary>
    internal Grid Veu => VeuDoDialogo;
}
