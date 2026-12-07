# Arquitetura do Desinstalador

## 1. Objetivo e regra de negócio

Substituir os desinstaladores pagos por um programa próprio, moderno e confiável, que:

1. lista os programas instalados;
2. executa o desinstalador **oficial** de cada programa;
3. varre o que **sobrou** (arquivos, registro, serviços, tarefas) e **classifica o risco** de remover cada item;
4. remove apenas o que o usuário aprovar, **com backup** para poder desfazer.

A parte mais sensível é o item 3: um falso positivo pode apagar algo que não devia. Por isso a classificação é isolada, parametrizada e testada.

## 2. Camadas (e por quê)

| Camada | Depende de | Responsabilidade |
|---|---|---|
| `Core` | nada | Modelos, contratos (interfaces) e a regra de classificação. Testável em qualquer sistema. |
| `Infrastructure.Windows` | Core | Tudo que fala com o Windows: registro, MSI, Store, arquivos, ETW. |
| `Service` | Core, Infrastructure | Processo **elevado** (administrador) que executa as operações privilegiadas. |
| `UI` | Core, Infrastructure | Interface WinUI 3 (MVVM). Roda como usuário comum. |

A seta de dependência sempre aponta para o `Core`. Assim, trocar a interface ou o jeito de ler o Windows não altera as regras de negócio.

**Por que a UI não roda como administrador:** princípio do menor privilégio. Só as operações que realmente exigem privilégio (remover chaves em `HKLM`, apagar pastas protegidas) passam pelo `Service`. Isso reduz o estrago caso haja algum bug.

## 3. Como a classificação de restos funciona (passo a passo)

O varredor (`IVarredorResiduos`) apenas **encontra candidatos**. Quem decide é o `ClassificadorResiduos`:

1. **Barreira de segurança.** Se o caminho está numa área crítica (`\Windows`, `HKLM\SYSTEM`, `\Program Files` em si, a pasta `\Users\<nome>\Desktop`...), o nível é **Protegido** e nada mais é avaliado. Nenhuma pontuação "libera" um caminho protegido. As regras valem em qualquer unidade (`C:`, `D:`...).
2. **Soma de evidências** (pesos em `OpcoesClassificacao`):

   | Evidência | Pontos |
   |---|---|
   | Dentro da pasta de instalação **confiável** do programa (ou é a chave `Uninstall` dele) | +70 |
   | Trecho do caminho **igual** ao nome do programa | +60 |
   | Trecho do caminho **contém** o nome do programa | +40 |
   | Trecho corresponde à **editora** (evidência fraca: é compartilhada) | +25 |
   | Parece pertencer a **outro programa instalado** | −60 |

3. **Pontuação → nível:** ≥ 70 **Seguro** · ≥ 40 **Moderado** · ≥ 20 **Avançado** · abaixo disso o candidato é descartado.
4. **Seleção padrão:** apenas **Seguro** vem marcado. **Protegido nunca** vem marcado e o removedor deve recusá-lo.

Cuidados contra falsos positivos (todos com testes):

- **Nome normalizado:** `7-Zip 23.01 (x64)` e `7zip` são tratados como iguais (sem acento, versão, arquitetura, "Inc.").
- **Nomes curtos:** correspondência parcial só vale com 5+ caracteres; igualdade com 3+. Um programa chamado "Go" não casa com "Google".
- **Parte variável do caminho:** só os trechos *depois* de uma pasta conhecida entram na comparação. Assim, um usuário chamado "Foo" não faz `\Users\Foo\Desktop` parecer resto do programa "Foo".
- **Local de instalação genérico** (`C:\Program Files`) **não conta** como evidência.
- **Vizinhos:** itens dentro da pasta de outro programa, ou com o nome exato de outro programa, perdem pontos. Versões x86/x64 do mesmo programa não se penalizam.
- **Exceção legítima:** `...\Uninstall\<programa>` fica dentro de `HKLM\SOFTWARE\Microsoft` (protegido), mas é um resto que precisa poder ser removido.

Nada é fixo no código: pesos, limiares, listas de proteção e nível de seleção automática vêm de `OpcoesClassificacao`.

### 3.1 Como o varredor funciona

O `VarredorResiduosComposto` soma várias **fontes** (`IFonteResiduos`), cada uma independente e **somente leitura**:

| Fonte | O que procura | Observações |
|---|---|---|
| `VarredorArquivos` | Pasta de instalação + pastas com o nome/editora nas raízes (Program Files, ProgramData, AppData...) | Ignora links simbólicos; profundidade máxima configurável (padrão 2) |
| `VarredorAtalhos` | Arquivos `.lnk` e pastas do Menu Iniciar/Área de Trabalho | Compara só o nome (ler o destino do atalho exige COM; fica para depois) |
| `VarredorRegistro` | Chaves em `HKCU/HKLM\SOFTWARE`, a chave `Uninstall` que ficou e valores em `Run` | Pula `Microsoft`, `Classes`, `Policies` |
| `VarredorServicos` | Serviços pelo nome ou pelo executável (`ImagePath`) na pasta do programa | Devolve o NOME do serviço (o caminho do registro é área protegida) |
| `VarredorTarefas` | Tarefas agendadas pelo nome | Lê `System32\Tasks`; pode exigir administrador |

Regras de busca (em `TermosBusca`, no Core):
- **Casou pelo NOME** → a pasta/chave inteira é UM candidato e não se desce nela (evita milhões de itens).
- **Casou só pela EDITORA** → é devolvida e **continua sendo explorada**, pois o produto está dentro (`Acme\Foo`).
- Os mesmos tamanhos mínimos de nome do classificador valem aqui, para os dois concordarem.

O varredor **não decide nada**: só encontra. Cada candidato passa depois pelo classificador (seção 3). Falhas são isoladas: se uma pasta, uma chave ou uma fonte inteira falhar, o log registra **qual** (pasta/chave/fonte e o programa) e a varredura continua.
Há também um limite de candidatos por fonte e suporte a cancelamento.

Evidência extra para serviços e inicialização: o classificador lê o `Detalhe` do candidato (linha de comando) e, se o executável fica na pasta de instalação confiável, soma +70. As chaves `...\CurrentVersion\Run` são exceção à proteção de `HKLM/HKCU\SOFTWARE\Microsoft` (os **valores** delas podem ser removidos; a chave `Run` em si continua protegida).

## 4. Como o programa funciona depois de pronto

- **Instalação:** um `Setup.exe` (Inno Setup ou WiX) copia os arquivos, cria atalhos (Menu Iniciar/Área de Trabalho) e registra o programa em `Uninstall` — ele aparece na própria lista.
- **Permissões:** a UI abre sem administrador; operações privilegiadas vão ao `Service` (instalado como serviço do Windows). Alternativa mais simples: manifesto `requireAdministrator`.
- **Assinatura digital (Authenticode):** necessária para evitar o aviso do SmartScreen ao distribuir.
- **Integração:** menu de contexto ("Desinstalar com…"), ícone na bandeja, atualização automática (ex.: Velopack).

## 5. Roteiro (próximas etapas)

1. ✅ Estrutura da solução, modelos, contratos e classificação (com testes).
2. ✅ Provedor de programas via registro (Win32/MSI, 64/32 bits, usuário) — falta cobrir apps da Store (`PackageManager`).
3. ✅ Varredor de restos (somente leitura): pastas, atalhos, registro (inclui inicialização automática), serviços e tarefas agendadas — ver seção 3.1.
4. ⬜ Executor do desinstalador oficial (`UninstallString`, `msiexec`, silencioso, forçado).
5. ⬜ Backup/restauração (exportar chaves `.reg` + cópia de arquivos) e removedor com confirmação.
6. ⬜ Interface completa: detalhes do programa, revisão de restos por nível, lote, progresso.
7. ⬜ Monitor de instalações em tempo real (ETW, sem driver).
8. ⬜ Gerenciador de inicialização, extensões de navegador, exclusão segura, instalador `Setup.exe`.

## 6. Política de sala limpa

O comportamento de produtos comerciais é estudado por **observação** e pela documentação pública do Windows; **não se descompila nem se copia código ou recursos de terceiros**. Projetos open source são estudados respeitando suas licenças.
