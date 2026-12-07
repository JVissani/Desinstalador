using Desinstalador.Infrastructure.Windows;
using Desinstalador.Infrastructure.Windows.Elevado;
using Desinstalador.Infrastructure.Windows.Limpeza;
using Desinstalador.Service;

var builder = Host.CreateApplicationBuilder(args);

// Quando instalado como serviço do Windows, passa a responder aos comandos Iniciar/Parar do gerenciador de serviços.
// Fora do Windows Service (ex.: durante o desenvolvimento) roda como um console normal.
builder.Services.AddWindowsService(opcoes => opcoes.ServiceName = "DesinstaladorServico");

// Quem pode falar com o serviço: lista de SIDs gravada na instalação (seção "Elevado" do appsettings.json).
var opcoesElevado = new OpcoesElevado
{
    UsuariosPermitidos = builder.Configuration.GetSection("Elevado:UsuariosPermitidos").Get<string[]>() ?? Array.Empty<string>(),
};

// Registro das dependências (injeção de dependência): o Core define os contratos, aqui escolhemos as implementações.
// Aqui as implementações LOCAIS rodam elevadas; a interface é que usa as versões remotas.
builder.Services.AddInfraestruturaWindows();
builder.Services.AddServidorElevado(opcoesElevado);
builder.Services.AddHostedService<Worker>();

var host = builder.Build();

// A pasta de backups só pode ser gravada por SYSTEM/Administradores (o serviço restaura dela como SYSTEM).
ProtecaoPastaBackup.Aplicar(host.Services.GetRequiredService<OpcoesBackup>().PastaRaiz);

await host.RunAsync();
