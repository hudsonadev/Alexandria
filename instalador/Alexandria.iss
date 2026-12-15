; ============================================================================================================
; ALEXANDRIA - script do instalador (Inno Setup 6.x). E7-4 parte B; ARCHITECTURE 7(e).
;
; NAO compile na mao com valores fixos: use tools\gerar-instalador.ps1, que passa por /D:
;   /DVersao=<versao>             (obrigatorio; vem do VERSAO.txt da pasta publicada = Directory.Build.props)
;   /DPastaPublicada=<pasta>      (obrigatorio; saida de tools\publicar.ps1, ja verificada)
;   /DPastaSaida=<pasta>          (opcional; o script de build usa /O e /F do ISCC no lugar)
;
; AppId (NAO MUDAR NUNCA): identifica o aplicativo para o Inno. E ele que faz o instalador novo atualizar
; por cima do antigo (mesma pasta, mesma chave de desinstalacao) em vez de instalar uma segunda copia.
; GUID gerado uma unica vez em 2026-12-13 (E7-4 parte B). Na linha AppId a chave de abertura vai duplicada
; ({{), que e o escape do Inno; o GUID real e 99F5BE89-CFD4-4499-8D28-99176C256636.
;
; Principios (todos conferidos pelos testes de Infrastructure.Tests/Distribuicao):
;   - Por usuario, nunca administrador: PrivilegesRequired=lowest; nada em Program Files, ProgramData ou HKLM.
;   - Atualizar = rodar o Setup novo por cima; os dados em %LocalAppData%\ALEXANDRIA ficam intactos.
;   - Desinstalar NAO apaga os dados por padrao; so apaga se a pessoa responder Sim a uma pergunta cujo padrao e Nao.
;   - Nada e baixado nem executado da internet. WebView2 ausente: so uma mensagem informativa.
;   - O instalador nao e assinado (SmartScreen avisara; ARCHITECTURE 7(e) item 6).
; ============================================================================================================

#ifndef Versao
  #error "Defina a versao: ISCC /DVersao=0.1.0 ... (use tools\gerar-instalador.ps1)"
#endif
#ifndef PastaPublicada
  #error "Defina a pasta publicada: ISCC /DPastaPublicada=<pasta> ... (use tools\gerar-instalador.ps1)"
#endif
#ifndef PastaSaida
  #define PastaSaida SourcePath + "..\artefatos\instalador"
#endif

; Marca (G6, design/alexandria/icone/MARCA.md secao 5). Caminhos relativos a esta pasta (SourcePath), sem caminho absoluto.
; PNG nas imagens do assistente exige Inno Setup 6.5.2 ou mais novo (WizardImageFile/WizardSmallImageFile aceitam varias escalas separadas por virgula).
#if Ver < 0x06050200
  #error "Este instalador exige Inno Setup 6.5.2 ou mais novo (imagens PNG do assistente). Atualize o Inno Setup 6."
#endif
#define PastaDaMarca SourcePath + "..\design\alexandria\icone\final\png\"
#define IconeDoApp SourcePath + "..\src\Alexandria.Desktop\Alexandria.ico"

[Setup]
AppId={{99F5BE89-CFD4-4499-8D28-99176C256636}
AppName=ALEXANDRIA
AppVersion={#Versao}
AppPublisher=ALEXANDRIA
; Instalacao por usuario, sem elevacao. O Inno 6 resolve {autopf} etc. para a pasta do usuario neste modo,
; mas este script nao usa constantes de maquina de proposito.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\ALEXANDRIA
DisableProgramGroupPage=yes
; Arquitetura: so x64 (ARCHITECTURE 7(f)). "x64compatible" exige Inno Setup 6.3 ou mais novo; este script exige 6.5.2 (ver o #if Ver acima).
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 10 22H2 (build 19045) ou superior (DEC-004).
MinVersion=10.0.19045
OutputDir={#PastaSaida}
OutputBaseFilename=Alexandria-{#Versao}-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; Marca do farol: icone do Setup, imagem grande (1x e 2x) e pequena (1x e 2x) do assistente. Fundo noite para a sobra nunca ficar branca.
SetupIconFile={#IconeDoApp}
WizardImageFile={#PastaDaMarca}inno-assistente-grande-164x314.png,{#PastaDaMarca}inno-assistente-grande-328x628.png
WizardSmallImageFile={#PastaDaMarca}inno-assistente-pequena-58.png,{#PastaDaMarca}inno-assistente-pequena-116.png
WizardImageBackColor=#0E1726
; Um unico Setup por vez.
SetupMutex=ALEXANDRIA-Setup
; Desinstalacao: entrada em HKCU (automatica em modo por usuario), com nome, icone e publicador.
UninstallDisplayName=ALEXANDRIA
UninstallDisplayIcon={app}\Alexandria.exe
; Fechar o app se estiver aberto: o Inno (Gerenciador de Reinicializacao do Windows) lista os programas que usam
; arquivos a substituir e PERGUNTA se pode fecha-los; nao encerra nada sem avisar. Nao reinicia o app sozinho.
; CONFERIDO NO ISCC (G6): "ForceCloseApplications" NAO existe neste Inno; so CloseApplications (que pergunta antes de fechar).
CloseApplications=yes
RestartApplications=no

[Languages]
; VERIFICAR NO ISCC: BrazilianPortuguese.isl acompanha o Inno Setup 6 (pasta Languages), mas isso NAO foi conferido
; nesta maquina (sem Inno instalado). A guarda abaixo usa o idioma se o arquivo existir e cai para o ingles se nao.
; As perguntas e avisos proprios deste script (secao [Code]) ja estao em portugues de qualquer forma.
#if FileExists(CompilerPath + "Languages\BrazilianPortuguese.isl")
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
#else
  #pragma message "BrazilianPortuguese.isl nao encontrado: o assistente ficara em ingles."
Name: "english"; MessagesFile: "compiler:Default.isl"
#endif

[Tasks]
; Atalho na Area de Trabalho: opcional e DESMARCADO por padrao.
Name: "atalhodesktop"; Description: "Criar um atalho na &Área de Trabalho"; GroupDescription: "Atalhos adicionais:"; Flags: unchecked

[Files]
; Tudo da pasta publicada (app, extractor\, Viewer\, runtime autocontido). Os avisos de terceiros vao na linha seguinte.
Source: "{#PastaPublicada}\*"; DestDir: "{app}"; Excludes: "THIRD-PARTY-NOTICES.txt"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#PastaPublicada}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; Atualizar por cima: limpa so a pasta do PROGRAMA antes de copiar, para nao sobrar DLL de versao anterior.
; Os dados da biblioteca ficam em %LocalAppData%\ALEXANDRIA (outra pasta) e nunca sao tocados aqui.
Type: filesandordirs; Name: "{app}\*"

[Icons]
Name: "{userprograms}\ALEXANDRIA"; Filename: "{app}\Alexandria.exe"; WorkingDir: "{app}"
Name: "{userprograms}\ALEXANDRIA - Avisos de terceiros"; Filename: "{app}\THIRD-PARTY-NOTICES.txt"
Name: "{userdesktop}\ALEXANDRIA"; Filename: "{app}\Alexandria.exe"; WorkingDir: "{app}"; Tasks: atalhodesktop

[Run]
Filename: "{app}\Alexandria.exe"; Description: "Abrir o ALEXANDRIA agora"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent unchecked

[Code]
const
  // Identificador do WebView2 Runtime (Evergreen) no registro do Edge Update.
  GuidDoWebView2 = '{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  // Mesmo endereco que o proprio aplicativo mostra (SequenciaDePartida.UrlDoWebView2).
  EnderecoDoWebView2 = 'https://developer.microsoft.com/microsoft-edge/webview2/';

// Versao instalada do WebView2 ('' se a chave ou o valor pv nao existe, ou se for 0.0.0.0).
function VersaoValida(const Versao: String): Boolean;
begin
  Result := (Versao <> '') and (Versao <> '0.0.0.0');
end;

// Runtime instalado para a maquina (HKLM, no no 32 bits) ou so para o usuario (HKCU).
function WebView2Instalado(): Boolean;
var
  Versao: String;
begin
  Result := False;
  if RegQueryStringValue(HKLM, 'SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\' + GuidDoWebView2, 'pv', Versao) then
    if VersaoValida(Versao) then
      Result := True;
  if not Result then
    if RegQueryStringValue(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\' + GuidDoWebView2, 'pv', Versao) then
      if VersaoValida(Versao) then
        Result := True;
end;

// Pre-requisito: so INFORMA. Nao baixa nem executa nada; a instalacao segue e o aplicativo mostra o aviso ao abrir.
function InitializeSetup(): Boolean;
begin
  Result := True;
  if not WebView2Instalado() then
    SuppressibleMsgBox(
      'O ALEXANDRIA usa o WebView2 Runtime da Microsoft para exibir os PDFs, e ele não foi encontrado neste computador.' + #13#10 + #13#10 +
      'A instalação vai continuar, mas o aplicativo só abrirá os livros depois que o runtime for instalado.' + #13#10 +
      'Baixe o "Evergreen" (instalador do Runtime) em:' + #13#10 + #13#10 +
      EnderecoDoWebView2 + #13#10 + #13#10 +
      'Este instalador não baixa nem executa nada da internet.',
      mbInformation, MB_OK, IDOK);
end;

// Apaga a pasta de dados do usuario. So e chamada depois de um Sim explicito.
procedure ApagarDadosDoUsuario(const Pasta: String);
begin
  // Trava de seguranca: so apaga uma pasta cujo nome final seja ALEXANDRIA dentro de %LocalAppData%.
  if CompareText(Pasta, ExpandConstant('{localappdata}\ALEXANDRIA')) = 0 then
    DelTree(Pasta, True, True, True);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  PastaDeDados: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    PastaDeDados := ExpandConstant('{localappdata}\ALEXANDRIA');
    // Desinstalacao silenciosa nunca apaga dados. Com janela, pergunta; o botao padrao e NAO.
    if DirExists(PastaDeDados) and (not UninstallSilent()) then
    begin
      if SuppressibleMsgBox(
        'O ALEXANDRIA foi removido. Seus livros, anotações, índice de busca e backups continuam guardados em:' + #13#10 + #13#10 +
        PastaDeDados + #13#10 + #13#10 +
        'Deseja APAGAR também esses dados? Isso apaga todos os livros da biblioteca, anotações, marcadores e backups ' +
        'que estiverem nessa pasta, e NÃO pode ser desfeito.' + #13#10 + #13#10 +
        'Se pretende reinstalar o ALEXANDRIA depois, escolha Não.',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
        ApagarDadosDoUsuario(PastaDeDados);
    end;
  end;
end;
