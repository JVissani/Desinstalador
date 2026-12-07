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
| `Apresentacao` | Core | ViewModels (MVVM) das telas: máquina de estados do assistente, seleção por nível, desfazer. Sem tipos do WinUI, por isso é testável em qualquer sistema. |
| `UI` | Apresentacao, Core, Infrastructure | Só XAML e código de tela (diálogos, navegação) ligados aos ViewModels. Roda como usuário comum. |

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

### 3.2 Como o executor do desinstalador oficial funciona

Fluxo: **planejar → executar → interpretar o código de saída → verificar**.

1. **Planejar** (`PlanejadorDesinstalacao`, no Core, função pura e muito testada) decide o que rodar em cada modo:

   | Situação | Padrão | Silencioso | Forçado |
   |---|---|---|---|
   | Windows Installer (MSI) | `msiexec /x {GUID}` | `msiexec /x {GUID} /qn /norestart` | nada é executado |
   | Inno Setup (`unins000.exe`) | comando do programa | + `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART` | nada é executado |
   | Programa com `QuietUninstallString` | comando do programa | o comando silencioso dele | nada é executado |
   | Qualquer outro | comando do programa | **cai para o padrão e avisa** (não adivinhamos opções) | nada é executado |

   O Windows costuma gravar `msiexec /I{GUID}` (abre "modificar/reparar"); o planejador sempre converte para `/x` (remover).
2. **Segurança:** só são executados caminhos completos com letra de unidade terminando em `.exe`, ou `msiexec`/`rundll32`. Nomes soltos (`setup.exe`), caminhos de rede, scripts e `cmd.exe` são recusados **antes** de chegar ao sistema. Nada passa por um shell (sem `&`, `|`).
3. **Executar** (`ExecutorProcessosWindows`): usa ShellExecute para que desinstaladores que exigem administrador funcionem; pede elevação (UAC) só para programas da máquina e só se o processo atual não for administrador. Há tempo limite (padrão 30 min); ao estourar, o desinstalador **não é encerrado à força** (poderia deixar o programa pela metade).
4. **Interpretar** (`InterpretadorCodigoSaida`): `0` = ok; MSI `3010`/`1641` = ok mas reiniciar; `1605` = já removido; `1602` = cancelado; `1618` = outra instalação em andamento; `1223`/`740` = permissão de administrador negada.
5. **Verificar:** muitos desinstaladores copiam-se para o Temp e encerram o processo original na hora, enquanto a remoção real continua. Por isso, após o código de saída "ok", o executor consulta a lista de programas até o alvo sumir (padrão: até 30 s). Se o programa continuar lá, o resultado é **falha** com explicação (ex.: o usuário clicou em "Cancelar" e o instalador ainda saiu com código 0).

O executor nunca lança exceção por falha do desinstalador: devolve `ResultadoDesinstalacao` com a mensagem, sempre citando o programa e o Id nos logs. Só o cancelamento pelo chamador propaga `OperationCanceledException`.

#### Trava: restos só depois da desinstalação oficial

Limpar restos com o programa ainda instalado apaga a pasta de instalação (com o `uninstall.exe`) e a chave `Uninstall` antes de o desinstalador oficial rodar — e quebra a desinstalação. Por isso:

1. O assistente tem **um botão só** ("Desinstalar"): roda o desinstalador oficial e, depois, o `IVerificadorInstalacao` (`VerificadorInstalacao`, no Core) **relê o registro** procurando o programa pelo Id (a chave `Uninstall`). O código de saída sozinho não basta.
2. Chave sumiu → varredura e revisão. Chave ainda lá, desinstalador falhou, cancelado ou erro ao reler → tela de falha com **"O programa ainda está instalado. Rode a desinstalação oficial antes de limpar os restos."** e "Tentar de novo". A varredura nem roda, então nenhum item aponta para a pasta/chave de um programa instalado.
3. Defesa em profundidade: `ServicoLimpezaResiduos.LimparRestosDoProgramaAsync` relê o registro **de novo** na hora de remover e recusa (sem backup, sem remoção, `ResultadoLimpeza.MotivoBloqueio`) se o programa constar como instalado. Sem verificador configurado, lança `InvalidOperationException`. (`LimparAsync`, sem programa, continua existindo para a tela de inicialização.)
4. **Exceção consciente — entrada órfã:** chave presente, mas sem desinstalador utilizável (comando vazio ou `.exe` que não existe mais). Comandos recusados por segurança (`.bat`, caminho sem unidade) **não** contam como órfãos. Nesse caso a tela avisa e oferece "Remover entrada órfã e restos"; só esse clique explícito libera a limpeza (`permitirEntradaOrfa`). O modo "Forçado" saiu da tela: o caso que ele cobria é exatamente o da entrada órfã.

### 3.3 Backup e remoção de restos

**Regra central: sem backup completo, nada é removido.** O `ServicoLimpezaResiduos` (Core) faz: filtrar → **backup** → **remoção**.

1. **Filtro:** itens protegidos, de tipo ainda não suportado ou duplicados são separados e voltam como falha com o motivo; eles **não** bloqueiam os demais.
2. **Backup** (`ServicoBackup`): cada ponto de restauração é uma pasta (`manifesto.json` + `dados\`).
   - Pastas e arquivos são copiados (sem seguir links simbólicos), cada um com **SHA-256**; limite de tamanho configurável (padrão 2 GiB) — se estourar, o backup falha **antes** de copiar.
   - Registro: a árvore é exportada com o **tipo original** de cada valor (DWORD, QWORD, binário, multi-string e texto com `%VARIAVEIS%` **sem expandir**), com limites de profundidade e de quantidade de chaves.
   - O manifesto é gravado **por último e de forma atômica**; pasta sem manifesto = backup incompleto, nunca usado. Qualquer falha **apaga o backup parcial** e cita o item que falhou.
3. **Remoção** (`RemovedorResiduos`), com três camadas de proteção independentes do nível recebido (o item pode ter sido forjado):
   - nível `Protegido` é recusado;
   - o caminho é conferido **de novo** (`ProtecaoCaminhos`), que também trata como protegido tudo que for **ambíguo**: `..`, nomes 8.3 (`PROGRA~1`), ponto/espaço no fim, curingas, fluxos `arquivo:fluxo`, prefixo `\\?\` e caminhos de rede;
   - raízes de disco e de hive do registro nunca são apagadas.
   Links simbólicos: remove-se só o link, nunca o destino. Arquivos somente leitura têm o atributo limpo antes de apagar. Item que já não existe conta como removido. Falha em um item é registrada com o caminho exato e os demais seguem.
4. **Restauração:** confere o SHA-256 de cada cópia **antes** de devolvê-la (cópia adulterada/corrompida não volta ao sistema); uma entrada com problema não impede as outras; o resultado lista cada falha.

**Progresso item a item:** `IServicoBackup.CriarAsync` e `IRemovedorResiduos.RemoverAsync` aceitam um `IProgress<ProgressoItem>`. Cada item reporta *iniciado → concluído/falhou* nas fases Backup e Remoção (com o motivo da falha); itens recusados antes de tudo (protegidos, sem suporte) chegam como falha com `Total = 0`. A tela mostra uma linha por item (anel enquanto processa, situação, motivo) e uma barra geral (1ª metade backup, 2ª remoção). Pelo serviço elevado, o progresso viaja no mesmo pipe como mensagens intermediárias (`Final = false`) antes da resposta final, escritas por **um único escritor** para manter a ordem. O ViewModel entrega o progresso à thread da tela (contexto capturado na criação) — `ProgressoDireto<T>` evita o atraso do `Progress<T>` padrão.

**Limitações conhecidas (a tratar):**
- Serviços e tarefas: ver a subseção abaixo (3.4). Sem o `IGerenciadorSistema` configurado, continuam aparecendo como "ainda não é suportada".
- Cada `sc.exe`/`schtasks.exe` roda com pedido de administrador (`runas`); sem o serviço elevado (seção 3.5), o Windows pode mostrar **um aviso do UAC por comando**.
- Arquivos em uso (travados): se a exclusão falha por violação de compartilhamento (erro 32/33) ou acesso negado, o item é
  agendado para ser apagado no próximo boot (`MoveFileEx` com `DELAY_UNTIL_REBOOT`, que grava em `PendingFileRenameOperations`).
  Ele não conta como "removido": vira `AgendadoNoReinicio` e a tela mostra um aviso para reiniciar. Em pastas, o que não está em
  uso é apagado na hora e o restante é agendado (arquivos primeiro, pastas de dentro para fora). Ao **restaurar** um backup, o
  agendamento daquele caminho é cancelado (edita o multi-string do registro), senão o reinício apagaria o que acabou de voltar.
  Limitações: exige administrador (o valor fica em HKLM); "acesso negado" pode ser um programa em execução ou uma ACL, e não dá
  para distinguir; sem agendador disponível o item continua sendo falha com o motivo original.
- Permissões (ACL), proprietário e fluxos alternativos NTFS **não** são preservados no backup/restauração.
- A pasta de backups (padrão `%ProgramData%\Desinstalador\Backups`) herda as permissões do ProgramData e pode conter dados de usuários; restringir o acesso a administradores está no roteiro.
- A listagem de backups existe (`IServicoBackup.ListarAsync`, usada na tela "Desfazer"); a expiração automática de backups antigos ainda não.

### 3.4 Serviços e tarefas agendadas

Usam as ferramentas oficiais do Windows (`sc.exe` e `schtasks.exe`, chamadas pelo caminho completo em System32, nunca pelo PATH) através de `IGerenciadorSistema`, que os testes substituem por um falso.

- **Serviço — backup:** exportação completa da chave `HKLM\SYSTEM\CurrentControlSet\Services\<nome>` (ImagePath, Start, dependências, parâmetros). **Restauração:** recria a chave; o Windows só relê serviços na inicialização, então **é preciso reiniciar** para o serviço voltar (o log avisa).
- **Serviço — remoção:** `sc stop` (resultado só informativo) e `sc delete`. Aceita como sucesso: serviço inexistente (1060) e "marcado para exclusão" (1072, some no reinício). A decisão de remover usa o que está **no registro**, não só o nome: recusa **drivers** (tipos 1, 2 e 8), serviços do **svchost.exe** e executáveis em área protegida. Nome com `\ / " : * ? < > |`, controle ou começando com `-` é recusado.
- **Tarefa — backup:** cópia do XML da tarefa em `System32\Tasks` (com SHA-256); se o item é uma **pasta** de tarefas, cada XML dentro dela. O caminho é resolvido e conferido para **nunca sair** da pasta de tarefas. **Restauração:** `schtasks /Create /XML`, só depois de conferir o SHA-256 do XML.
- **Tarefa — remoção:** `schtasks /Delete` por tarefa (pasta = uma a uma; falhas individuais são listadas). `\Microsoft\Windows\...` e `..`/curingas/aspas são recusados. Pasta de tarefas vazia pode permanecer (inofensiva).
- **Regra comum:** o removedor só aceita o que o backup soube salvar (mesmo `ValidadorSistema`); item recusado vira falha isolada e **não** bloqueia os demais nem o backup.
- **Ainda não testado no Windows real:** a chamada real a `sc.exe`/`schtasks.exe` e a restauração real de tarefas. Teste numa máquina virtual.

### 3.5 Serviço elevado (administrador)

A interface roda como usuário comum; o `Desinstalador.Service` (SYSTEM) executa backup, restauração e remoção. O aviso do UAC aparece **uma vez**, ao instalar o serviço (`scripts\instalar-servico.ps1`). Na partida, a interface faz um *ping* de 1 s; se o serviço responde, `IServicoBackup` e `IRemovedorResiduos` passam a ser as versões **remotas** (o resto do programa nem percebe); se não, o app segue com as locais.

- **Canal:** named pipe `Desinstalador.Elevado`, mensagens com tamanho + JSON (máx. 4 MiB, validado antes de alocar), um pedido por conexão.
- **Só 5 operações** (ping, criar backup, restaurar, listar, remover). **Não existe "executar comando"**: o serviço faz só o que o Desinstalador já faz, com as mesmas validações.
- **Quem pode falar (duas camadas):** (1) a ACL do pipe — SYSTEM e Administradores (controle total), os SIDs listados na instalação (leitura/escrita) e **rede negada**; (2) a cada pedido o serviço identifica o cliente (`RunAsClient`) e só aceita administrador elevado ou SID da lista. O pipe é criado com `FirstPipeInstance` para ninguém ocupar o nome antes do serviço.
- **O cliente não é confiável:** o serviço ignora o "nível" dos itens (repete proteção de caminho, driver, svchost...), limita itens por pedido, não copia no backup caminhos protegidos (não vira "leitor" do sistema) e, para restaurar, recebe só o **Id** — a pasta vem do cadastro do próprio serviço, nunca do cliente. A pasta de backups tem ACL só para SYSTEM/Administradores (um backup forjado restauraria arquivos como SYSTEM).
- **Robustez:** cliente que manda lixo ou fica calado não derruba nem prende o serviço (tempo limite de leitura, máx. de conexões simultâneas); falha do pedido inteiro volta como falha de cada item.
- **Limitações:** o cliente não verifica que o pipe pertence ao serviço verdadeiro (um programa que ocupasse o nome antes do serviço subir só receberia listas de itens, sem ganhar privilégio); a remoção não exige, no servidor, um backup prévio (a ordem "backup → remoção" é garantida pelo orquestrador no cliente); o instalador do serviço precisa colocar o `.exe` em pasta que usuário comum não altera; **nada disto rodou em Windows real** (ACL, `RunAsClient` e o script `.ps1`), então teste numa máquina virtual.

### 3.6 Monitor de instalações (foto antes/depois)

**Ideia:** em vez de adivinhar por nome o que um programa deixou, observamos o que o instalador **criou**. O usuário liga o monitor *antes* de instalar; ele tira uma foto do sistema, o usuário instala, e uma segunda foto é comparada com a primeira. O resultado vira um **perfil** guardado em JSON, e na desinstalação o varredor devolve esses itens como candidatos de alta confiança.

**Por que foto e não rastreio em tempo real (ETW):** a foto é determinística, só lê o sistema (sem driver e sem administrador para observar) e é testável fora do Windows. O custo é não saber *quem* mexeu; por isso há um filtro de ruído. O rastreio ETW por processo fica como evolução futura.

Passo a passo:
1. **Foto (`CapturadorInstantaneo`, somente leitura):** percorre `Program Files`, `ProgramData`, `AppData`, menus Iniciar, Área de Trabalho, `System32\Tasks` (tarefas) e as chaves `HKLM\SOFTWARE`, `HKCU\SOFTWARE` e `Services`. Guarda tamanho+data de arquivos e um resumo (hash) do dado dos valores de registro. Não segue links, tem profundidade e limite de itens (foto truncada fica marcada) e isola falhas por pasta/chave.
2. **Comparação (`ComparadorInstantaneos`, função pura):** separa *adicionados*, *alterados* e *removidos*; a chave é (tipo, caminho) sem diferenciar maiúsculas de minúsculas. O `FiltroRuido` descarta `Temp`, `Prefetch`, `WinSxS`, logs, caches, histórico do Explorer etc. Na dúvida, descarta.
3. **Perfil (`ConstrutorPerfil`):** entram **só os adicionados** (alterados já existiam e podem ser do Windows ou de outro programa). Itens dentro de uma pasta/chave nova não são repetidos. A chave `...\Uninstall\<Id>` nova liga o perfil ao programa (`ProgramaId`).
4. **Uso (`VarredorPerfilMonitor`):** devolve os itens do perfil que **ainda existem**, marcados como `ConfirmadoPeloMonitor`. O classificador os trata como *Seguro*, **mas área protegida continua protegida** e a proteção dupla da remoção segue valendo.
5. **Tela:** *Monitor de instalações* (Começar → instalar → Finalizar → revisar/desmarcar e nomear → Salvar). O ViewModel é singleton porque a foto "antes" mora nele enquanto o usuário navega.

Limitações: não ajuda em programas já instalados; a foto "antes" fica só em memória (fechar o app durante a instalação reinicia o monitor); mudanças feitas por outros programas no intervalo podem entrar na lista, por isso a revisão manual; áreas fora das monitoradas não são vistas. O código do capturador nunca rodou num Windows real.

### 3.7 Programas da inicialização

**O que lista:** valores das chaves `Run` (usuário atual, todos os usuários e 32 bits) e os arquivos das pastas *Inicializar* (usuário e comum). Cada entrada traz a origem, o comando e se está ativada.

**Ativar/desativar (reversível, não apaga nada):** usa o mesmo mecanismo do Gerenciador de Tarefas, a chave `...\Explorer\StartupApproved\{Run | Run32 | StartupFolder}`. O valor tem 12 bytes: o primeiro é `02` (ativado) ou `03` (desativado) e o restante é a data (FILETIME) de quando foi desativado. Valor ausente = ativado; `06` também conta como ativado. Como nada é apagado, esta ação não precisa de backup.

**Remover (definitivo):** a entrada vira um `ItemResidual` e passa pelo `ServicoLimpezaResiduos`, ou seja: **backup antes**, proteção dupla, falha isolada e *Desfazer* na tela de restauração (o valor de registro volta com o mesmo tipo e dado; o atalho volta com verificação SHA-256).

**Segurança:**
- Entradas cujo executável fica numa área protegida do Windows (ex.: `C:\Windows\System32\SecurityHealthSystray.exe`) ficam **travadas**: não podem ser desativadas nem removidas.
- O gerenciador **nunca confia na entrada recebida**: reencontra-a na lista atual pelo `Id` e recalcula a proteção. Uma entrada "forjada" com `Protegida = false` continua recusada, e uma que já não existe também.
- Entradas de todos os usuários (HKLM e pasta comum) exigem administrador para ser alteradas; sem ele a tela mostra o motivo e recarrega o estado real. A *remoção* delas usa o serviço elevado quando disponível.

Limitações: não cobre `RunOnce`, tarefas agendadas de logon, serviços de início automático (esses seguem nas seções 3.4/3.1), nem a pasta de inicialização de outros usuários. A leitura do estado depende do formato de `StartupApproved` observado no Windows 10/11; o código nunca rodou num Windows real.

### 3.8 Expiração de backups

Cada limpeza guarda um ponto de restauração; sem controle, a pasta de backups só cresce. `ExpiracaoBackups` (Core, puro) aplica uma `PoliticaExpiracao`: **idade máxima** (padrão 90 dias) e **mínimo a manter** (padrão 3). Os N pontos mais recentes **nunca** expiram, mesmo velhos, então o usuário sempre tem ao menos o último "Desfazer". `ListarExpiradosAsync` mostra o que seria apagado sem apagar nada; `ExpirarAsync` apaga ponto a ponto e uma falha (arquivo em uso, sem permissão) é registrada sem impedir os outros.

`IServicoBackup.ExcluirAsync` **recalcula a pasta pelo Id** (nunca usa o caminho do objeto recebido), apaga cópias somente leitura e, se a pasta for um link, remove só o link. Como a pasta de backups é restrita a administradores, a exclusão também existe no serviço elevado: a operação `ExcluirBackup` do pipe só aceita o **Id de um ponto que o serviço conhece** (mesma regra da restauração). A tela *Desfazer* ganhou "Excluir" por ponto e "Limpar backups antigos", ambos com confirmação.

### 3.9 Exclusão segura

`TrituradorArquivos` apaga de modo que o conteúdo não seja recuperável: por arquivo, limpa o atributo somente leitura → sobrescreve **N vezes** (padrão 3: aleatório, aleatório, **zeros** na última) com `WriteThrough` e `Flush(true)` entre passagens → trunca para 0 (some o tamanho dos metadados) → renomeia para um nome aleatório (some o nome original) → exclui. Abre com `FileShare.None`: arquivo em uso **falha sem ser sobrescrito**.

Segurança: tudo é validado **antes** de apagar; recusa raiz de disco, área protegida do Windows e caminho relativo; links têm só o link removido (nunca o destino); falha em um arquivo não interrompe os outros; cancelamento só vale **entre** arquivos (nenhum fica pela metade).

**É irreversível de propósito**: não passa pelo backup (seria contraditório) e só atua no que o usuário escolhe explicitamente, com confirmação. Limitação honesta: em **SSDs**, discos com *wear leveling*, pastas sincronizadas (OneDrive), cópias de sombra e snapshots, o sistema pode manter cópias antigas fora do alcance da sobrescrita; a defesa real nesses casos é a criptografia do disco. Também não cobre fluxos alternativos de dados (ADS) nem outros *hard links* do mesmo arquivo.

### 3.10 Extensões de navegador

`LeitorExtensoesNavegador` lista (somente leitura) as extensões do **Chrome, Edge e Brave** (`manifest.json` da versão mais nova de cada extensão, em todos os perfis; nomes `__MSG_...__` resolvidos pelos arquivos de idioma; estado ativado/desativado das preferências) e do **Firefox** (`extensions.json`, só as instaladas pelo usuário). O `AvaliadorRiscoExtensao` estima o risco pelas permissões: *Alto* = acesso a **todos os sites** + dado sensível (cookies, histórico, tráfego, comunicação com programas...), *Médio* = um dos dois, *Baixo* = nenhum. É um indicador, não um veredito.

**Por que não remove sozinho:** Chrome/Edge/Brave protegem as preferências com um código de integridade (MAC); apagar a pasta da extensão ou editar esses arquivos faz o navegador acusar corrupção, reinstalar ou redefinir configurações. O jeito suportado é a página de extensões do navegador, que o botão "Abrir no navegador" abre (`chrome://extensions`, `edge://extensions`, `brave://extensions`, `about:addons`). Não cobre Opera/Vivaldi nem extensões instaladas por política da empresa (essas não podem ser removidas pelo usuário de qualquer forma).

### 3.11 Instalador (Setup.exe)

`installer\Desinstalador.iss` (Inno Setup 6) e `installer\compilar-instalador.ps1` (publica a interface e o serviço **autocontidos** e chama o `ISCC.exe`). O instalador pede administrador e instala em `Program Files` (pasta que usuários comuns não alteram — requisito do serviço elevado), cria atalhos, fala português e traz a opção **desmarcada por padrão** "Instalar o serviço elevado". A desinstalação remove o serviço antes de apagar os arquivos e **preserva** os backups e os perfis do monitor (dados do usuário). O `AppId` do instalador é fixo e **não deve mudar** depois de publicado.

## 4. Como o programa funciona depois de pronto

- **Instalação:** um `Setup.exe` (Inno Setup ou WiX) copia os arquivos, cria atalhos (Menu Iniciar/Área de Trabalho) e registra o programa em `Uninstall` — ele aparece na própria lista.
- **Permissões:** a UI abre sem administrador; operações privilegiadas vão ao `Service` (instalado como serviço do Windows). Alternativa mais simples: manifesto `requireAdministrator`.
- **Assinatura digital (Authenticode):** necessária para evitar o aviso do SmartScreen ao distribuir.
- **Integração:** menu de contexto ("Desinstalar com…"), ícone na bandeja, atualização automática (ex.: Velopack).

## 5. Roteiro (próximas etapas)

1. ✅ Estrutura da solução, modelos, contratos e classificação (com testes).
2. ✅ Provedor de programas via registro (Win32/MSI, 64/32 bits, usuário) — falta cobrir apps da Store (`PackageManager`).
3. ✅ Varredor de restos (somente leitura): pastas, atalhos, registro (inclui inicialização automática), serviços e tarefas agendadas — ver seção 3.1.
4. ✅ Executor do desinstalador oficial (`UninstallString`, `msiexec`, silencioso, forçado) — ver seção 3.2.
5. ✅ Backup/restauração e removedor de restos (arquivos, pastas, atalhos, chaves e valores do registro) — ver seção 3.3. ✅ Serviços e tarefas agendadas (seção 3.4).
6. ✅ Interface completa (XAML não compilado ainda): lista → assistente (modo, desinstalador oficial, varredura) → revisão por nível → remoção em lote com confirmação → desfazer. Lógica testada em `Apresentacao`. ✅ Progresso item a item na limpeza (seção 3.3). ✅ Tela de detalhes do programa (todos os dados registrados, avisos de componente do sistema/sem desinstalador/Store, abrir pasta). ✅ Ordenação da lista (nome, editora, versão, tamanho, data; itens sem o dado ficam no fim).
7. ✅ Serviço elevado por named pipe (seção 3.5).
8. ✅ Monitor de instalações por foto antes/depois (seção 3.6). ⬜ Rastreio em tempo real (ETW) como evolução.
9. ✅ Gerenciador de programas da inicialização (seção 3.7). ✅ Extensões de navegador (seção 3.10), exclusão segura (3.9), instalador `Setup.exe` (3.11) e expiração de backups (3.8). ⬜ Falta: validar tudo numa VM Windows, assinatura de código do instalador, atualizações automáticas.

## 6. Política de sala limpa

O comportamento de produtos comerciais é estudado por **observação** e pela documentação pública do Windows; **não se descompila nem se copia código ou recursos de terceiros**. Projetos open source são estudados respeitando suas licenças.
