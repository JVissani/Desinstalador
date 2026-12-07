using Desinstalador.Infrastructure.Windows;
using Desinstalador.Service;

var builder = Host.CreateApplicationBuilder(args);

// Quando instalado como serviço do Windows, passa a responder aos comandos Iniciar/Parar do gerenciador de serviços.
// Fora do Windows Service (ex.: durante o desenvolvimento) roda como um console normal.
builder.Services.AddWindowsService(opcoes => opcoes.ServiceName = "DesinstaladorServico");

// Registro das dependências (injeção de dependência): o Core define os contratos, aqui escolhemos as implementações.
builder.Services.AddInfraestruturaWindows();
builder.Services.AddHostedService<Worker>();

await builder.Build().RunAsync();
