using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Infrastructure.Windows.Programas;
using Desinstalador.Service;

var builder = Host.CreateApplicationBuilder(args);

// Quando instalado como serviço do Windows, passa a responder aos comandos Iniciar/Parar do gerenciador de serviços.
// Fora do Windows Service (ex.: durante o desenvolvimento) roda como um console normal.
builder.Services.AddWindowsService(opcoes => opcoes.ServiceName = "DesinstaladorServico");

// Registro das dependências (injeção de dependência): o Core define os contratos, aqui escolhemos as implementações.
builder.Services.AddSingleton<IProvedorProgramas, ProvedorProgramasRegistro>();
builder.Services.AddSingleton<IClassificadorResiduos>(_ => new ClassificadorResiduos());
builder.Services.AddHostedService<Worker>();

await builder.Build().RunAsync();
