# PSITA

Pet virtual de calopsita em **Godot 4.7.2 com suporte a .NET**, com toda a lógica do jogo e todos os testes em **C#**. O projeto `Psita.csproj` usa **`net10.0` no computador** e seleciona **`net9.0` ao exportar para Android**, conforme os modelos desta versão do Godot. O launcher usa o SDK **.NET 10 LTS** e o jogo mantém o renderizador Compatibility.

## Executar

No CMD, na raiz do projeto, use:

```cmd
project.cmd run
project.cmd editor
project.cmd build
project.cmd test
project.cmd capture
project.cmd export-android
project.cmd install-android
```

`editor` abre o projeto, `run` executa o jogo, `build` compila o C#, `test` executa as suítes sem janela e `capture` renderiza as verificações visuais e salva imagens em `.work/`. `export-android` gera o APK de teste em `build/android/psita-debug.apk`; `install-android` também o instala e abre no aparelho autorizado. Sem argumentos, a ação é `run`. Todas as ações compilam o projeto antes de prosseguir. A entrada `project.cmd` chama diretamente o .NET e o launcher C# em `tools/Launcher/`, sem depender do PowerShell ou alterar a política de execução de scripts do Windows. Regras, telas, áudio e testes também são implementados em C#.

Neste ambiente, o SDK oficial **10.0.404** está em `.work/dotnet/`, com o pacote conferido por SHA-512, e o caminho do Godot .NET local está em `.work/development.json`. Essas configurações locais não precisam ser copiadas para outro computador.

Em outro ambiente, instale o **SDK .NET 10** e o **Godot 4.7.2 .NET**. O launcher procura o SDK local ou `dotnet` no PATH; para o Godot, usa a configuração local, a variável `GODOT4` ou os comandos `godot`/`godot4` no PATH. Também é possível informar os executáveis explicitamente:

```cmd
project.cmd editor --godot "C:\Godot\Godot_mono.exe"
```

Para argumentos adicionais do Godot, use `--`, por exemplo `project.cmd run -- --headless --quit-after 5`.

Com o editor aberto, aguarde a importação dos recursos e pressione **F5**. Escolha um nome, aqueça o ovo três vezes e cuide do filhote. **Ovo e filhote são as únicas fases ativas.** O filhote usa os sprites de humor da calopsita adulta e o alinhamento original dos acessórios; o ovo mantém sua própria arte.

O crescimento continua registrado até **60 pontos**, equivalentes a seis cuidados úteis, sem mudar para adulta. A transição para a fase adulta e a conquista `grownUp` estão desativadas, com o código preservado em comentários. Há **seis conquistas ativas**.

Use toque ou clique nos botões. **Tab** percorre os controles, **Enter/Espaço** ativa o botão em foco e **Esc** volta ou cancela uma confirmação. A navegação inferior reúne Início, Conquistas, Personalizar e Loja; o botão Ajuda abre instruções e opções de progresso.

Em **Dormir**, apague a luz para iniciar o sono. A calopsita usa a animação `dormindo`, recupera **5 pontos de energia por minuto** e continua descansando com o aplicativo fechado. O botão **Acordar** encerra o estado; atingir 100 de energia não a acorda automaticamente. Alimentação, higiene e brincadeiras exigem acordá-la primeiro. As outras necessidades continuam diminuindo.

A atividade Música toca uma melodia sintetizada pelo próprio Godot. As reações após cuidados duram **dois segundos de relógio real**, mesmo com a simulação lenta; depois, o pet volta ao estado calculado pelas necessidades atuais. A flutuação usa posições fracionárias a cada frame, mantendo a calopsita e os acessórios juntos; durante o sono o movimento é mais leve.

Os humores usam as artes de `assets/pet_anim/`, com três poses em ciclos de ida e volta, pausas próprias para cada estado e mistura curta entre frames. Alimentação usa os dois frames disponíveis. O quarto frame de tédio fica preservado em `art/source/unused/`, fora da sequência de três frames e da exportação. O ovo mantém sua arte original. As animações seguem o relógio real e continuam ao atualizar o HUD ou equipar acessórios.

## Organização

| Pasta | Responsabilidade |
| --- | --- |
| `scenes/` | Cena inicial do jogo. |
| `scripts/autoload/GameManager.cs` | Estado, regras, comandos e persistência. |
| `scripts/data/Catalog.cs` e `GameData.cs` | Catálogo de itens, fases, humores, conquistas e modelo do progresso. |
| `scripts/data/PetAnimations.cs` | Sequências, duração das poses e associação entre estados e frames. |
| `scripts/ui/Main.cs`, `UiKit.cs`, `PetPortrait.cs` e `StatBlock.cs` | Telas, navegação, tema e componentes reutilizáveis. |
| `scripts/audio/Melody.cs` | Síntese da melodia. |
| `assets/pet_anim/`, `assets/pets/` e `assets/icons/` | Animações fornecidas, arte original e ícones do protótipo. |
| `art/source/` | Fontes de arte, incluindo o arquivo Krita; fora da importação do jogo. |
| `art/source/unused/` | Artes únicas antigas, preservadas fora do app; duplicatas exatas reutilizam os frames ativos. |
| `tests/StateTests.cs`, `AnimationTests.cs`, `UiTests.cs` e `TestRunner.cs` | Testes C# de regras, animações e integração da interface. |
| `project.cmd` e `tools/Launcher/` | Entrada do CMD e launcher C# para compilação, execução e verificações. |
| `docs/` | Mapeamento dos requisitos e regras finais. |

## Progresso e backup

O progresso é salvo após ações, a cada dez segundos e ao sair/pausar. O arquivo fica em `user://calopset/progress.json`, dentro da pasta de dados de usuário do Godot, e a cópia automática anterior usa o sufixo `.bak`.

O formato continua sendo **JSON versão 1**, compatível com os salvamentos e backups da implementação anterior deste projeto Godot. A migração para C# preserva os nomes dos campos e as regras de validação. Progresso antigo com a fase adulta é carregado como filhote, preservando moedas, estoque, crescimento e histórico de conquistas.

A marca, os namespaces e o assembly agora usam PSITA/Psita. A pasta de dados antiga e o identificador Android `com.calopset.game` foram mantidos para continuar os saves e atualizar o aplicativo já instalado. `PSITA_SAVE_PATH` é a variável preferida; `CALOPSET_SAVE_PATH` continua aceita por compatibilidade.

Em **Ajuda → Exportar backup**, guarde uma cópia JSON onde preferir. **Restaurar backup** valida o arquivo e pede confirmação antes de substituir o progresso. Arquivos inválidos são recusados; quando o save principal está corrompido, o jogo tenta recuperar a cópia automática. Se ambas falharem, preserva os arquivos até uma ação explícita de criar, restaurar ou reiniciar. **Recomeçar com outro ovo** também exige confirmação.

## Testar pela linha de comando

Na raiz do projeto, execute:

```cmd
project.cmd test
project.cmd capture
```

O ponto de entrada é a cena **`tests/TestRunner.tscn`**, associada a `tests/TestRunner.cs`. Ela aceita os argumentos de usuário **`--suite=state`**, **`--suite=ui`** e **`--suite=all`**, informados após o separador `--` do Godot. `test` seleciona `all` com `--headless`; `capture` seleciona `ui` com renderização.

As suítes usam progresso isolado e acionam os controles por código C#, sem controlar mouse ou tela. A variável de ambiente `PSITA_SAVE_PATH` permite redirecionar o arquivo de progresso durante outras verificações. As capturas programáticas ficam em `.work/ui-*.png`.

Se `PSITA_APK_PATH` apontar para um APK, a suíte de estado também executa `tests/PackagingTests.cs`: confere as texturas ativas, as bibliotecas de execução e a exclusão dos arquivos estáticos de compilação e das classes de teste do app.

As regras e a relação RF01–RF13 estão em [docs/REQUISITOS.md](docs/REQUISITOS.md). A exportação e o teste no aparelho são descritos em [docs/ANDROID.md](docs/ANDROID.md). Gerar um APK não comprova o funcionamento em um dispositivo físico; essa validação exige um aparelho conectado.

## Android pelo CMD

Na raiz do projeto, `project.cmd export-android` compila e exporta um APK de depuração assinado. Para instalar, ative a depuração USB no celular, conecte-o ao computador, aceite a autorização e execute `project.cmd install-android`. O comando atualiza o aplicativo preservando seus dados; ele não desinstala uma versão existente. Se houver mais de um aparelho autorizado, use `project.cmd install-android --device SERIAL`.

O SDK Android local fica em `.work/android-sdk/`. Neste computador, o JDK Microsoft 21 já instalado é selecionado pela propriedade `javaSdk` de `.work/development.json`; o Godot aceita JDK 17 ou superior e recomenda 17. Caminhos alternativos podem ser definidos nas propriedades `androidSdk` e `javaSdk`. As variáveis `JAVA_HOME`, `ANDROID_HOME` e `ANDROID_SDK_ROOT` são aplicadas apenas aos processos abertos pelo launcher. Os caminhos usados no editor Godot também devem apontar para essas ferramentas, conforme [docs/ANDROID.md](docs/ANDROID.md). Abra o editor com `project.cmd editor` para que ele herde o SDK .NET usado pelo projeto.

Se o Windows exibir **“Uma política de Controle de Aplicativo bloqueou este arquivo”** ao carregar o launcher, a execução depende da aprovação desse aplicativo na política do computador. Alterar o nome do projeto ou recompilar não concede essa aprovação. A compilação e a exportação pelo SDK/Godot oficiais continuam disponíveis; nenhuma política de proteção é alterada pelo projeto.
