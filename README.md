# Desinstalador

Desinstalador moderno para Windows (WinUI 3), com varredura de restos, níveis de segurança e backup reversível.

> **Estado atual:** `Core` (modelos, contratos e classificação de restos), listagem de programas **varredor de restos (somente leitura)**, **executor do desinstalador oficial** e **backup + remoção de restos** (arquivos, pastas e registro), testados.
> A interface (`Desinstalador.UI`) ainda é um esqueleto que lista os programas instalados e não usa o varredor. As demais funções estão no roteiro em [`docs/ARQUITETURA.md`](docs/ARQUITETURA.md).

## Estrutura

```
Desinstalador/
├── src/
│   ├── Desinstalador.Core/                   # regras de negócio puras (net8.0, sem Windows)
│   ├── Desinstalador.Infrastructure.Windows/ # registro, MSI, ETW, arquivos (net8.0-windows)
│   ├── Desinstalador.Service/                # processo elevado (serviço do Windows)
│   └── Desinstalador.UI/                     # interface WinUI 3 (MVVM)
├── tests/
│   ├── Desinstalador.Core.Tests/             # testes xUnit da classificação e dos termos de busca
│   └── Desinstalador.Infrastructure.Windows.Tests/  # testes dos varredores (pastas temporárias + registro falso)
├── docs/ARQUITETURA.md
├── Desinstalador.sln                         # solução completa (só abre/compila no Windows)
└── Desinstalador.Core.slnf                   # filtro: tudo, exceto a UI (compila em Linux/CI)
```

## Como compilar

### No PC com Windows (solução completa)

Pré-requisitos:
1. **Visual Studio 2022** (17.8 ou superior) com as cargas de trabalho **"Desenvolvimento da área de trabalho com .NET"** e **"Windows App SDK C# Templates"** (ou o componente equivalente em *Componentes individuais*).
2. **SDK do .NET 8** (já vem com o Visual Studio).
3. **Modo Desenvolvedor** do Windows ativado (Configurações → Sistema → Para desenvolvedores).

Passos:
1. Abra `Desinstalador.sln` no Visual Studio.
2. Na barra superior, escolha a plataforma **x64** (ou ARM64) — a UI não aceita "Any CPU".
3. Defina `Desinstalador.UI` como projeto de inicialização e pressione **F5**.

Pela linha de comando (PowerShell):

```powershell
dotnet restore Desinstalador.sln
dotnet build Desinstalador.sln -c Debug -p:Platform=x64
dotnet test tests/Desinstalador.Core.Tests
dotnet test tests/Desinstalador.Infrastructure.Windows.Tests
```

### Só o Core, os testes e o serviço (qualquer sistema)

```bash
dotnet test Desinstalador.Core.slnf
```

## Aviso sobre a UI

O projeto `Desinstalador.UI` **não foi compilado** quando esta estrutura foi criada (o ambiente era Linux; WinUI 3 só compila no Windows).
Os pacotes e versões foram escolhidos e conferidos no NuGet, mas pode haver ajustes pequenos na primeira compilação no Visual Studio.
O `Core`, a `Infrastructure.Windows` e o `Service` foram compilados e há 197 testes (131 no `Core`, 66 na `Infrastructure.Windows`). Os testes dos varredores usam pastas temporárias e um registro falso; o acesso ao registro REAL (`RepositorioRegistroWindows`) a escrita REAL no registro (`RegistroEscritaWindows`) e a execução REAL de processos (`ExecutorProcessosWindows`) só foram compilados, não executados. **Teste a limpeza primeiro em uma máquina virtual.**

## Política de desenvolvimento (sala limpa)

O comportamento dos desinstaladores comerciais é estudado **apenas por observação** (Process Monitor, Autoruns) e pela documentação pública do Windows.
**Não** se descompila nem se copia código, recursos ou texto de produtos de terceiros. Projetos open source (como o BCUninstaller) podem ser estudados respeitando suas licenças.
