# CALOPSET

Pet virtual de calopsita em **Godot 4.7.2 com suporte a .NET**, com toda a lógica do jogo e todos os testes em **C#**. O projeto `Calopset.csproj` compila para **`net10.0`**, usa o SDK **.NET 10 LTS** e mantém o renderizador Compatibility.

## Executar

No CMD, na raiz do projeto, use:

```cmd
project.cmd run
project.cmd editor
project.cmd build
project.cmd test
project.cmd capture
```

`editor` abre o projeto, `run` executa o jogo, `build` compila o C#, `test` executa as suítes sem janela e `capture` renderiza as verificações visuais e salva imagens em `.work/`. Sem argumentos, a ação é `run`. Todas as ações compilam o projeto antes de prosseguir. A entrada `project.cmd` chama diretamente o .NET e o launcher C# em `tools/Launcher/`, sem depender do PowerShell ou alterar a política de execução de scripts do Windows. Regras, telas, áudio e testes também são implementados em C#.

Neste ambiente, o SDK oficial **10.0.404** está em `.work/dotnet/`, com o pacote conferido por SHA-512, e o caminho do Godot .NET local está em `.work/development.json`. Essas configurações locais não precisam ser copiadas para outro computador.

Em outro ambiente, instale o **SDK .NET 10** e o **Godot 4.7.2 .NET**. O launcher procura o SDK local ou `dotnet` no PATH; para o Godot, usa a configuração local, a variável `GODOT4` ou os comandos `godot`/`godot4` no PATH. Também é possível informar os executáveis explicitamente:

```cmd
project.cmd editor --godot "C:\Godot\Godot_mono.exe"
```

O auxiliar antigo `tools/Project.ps1` permanece disponível para ambientes onde scripts PowerShell já são permitidos. Para argumentos adicionais do Godot, use `--`, por exemplo `project.cmd run -- --headless --quit-after 5`.

Com o editor aberto, aguarde a importação dos recursos e pressione **F5**. Escolha um nome, aqueça o ovo três vezes e cuide do filhote. **Ovo e filhote são as únicas fases ativas.** O filhote usa os sprites de humor da calopsita adulta e o alinhamento original dos acessórios; o ovo mantém sua própria arte.

O crescimento continua registrado até **60 pontos**, equivalentes a seis cuidados úteis, sem mudar para adulta. A transição para a fase adulta e a conquista `grownUp` estão desativadas, com o código preservado em comentários. Há **seis conquistas ativas**.

Use toque ou clique nos botões. **Tab** percorre os controles, **Enter/Espaço** ativa o botão em foco e **Esc** volta ou cancela uma confirmação. A navegação inferior reúne Início, Conquistas, Personalizar e Loja; o botão Ajuda abre instruções e opções de progresso.

Os períodos de descanso são simulados, com recuperação imediata. A atividade Música toca uma melodia sintetizada pelo próprio Godot. As reações após cuidados duram **dois segundos de relógio real**, mesmo com a simulação lenta; depois, o pet volta ao estado calculado pelas necessidades atuais. A flutuação usa posições fracionárias a cada frame, mantendo a calopsita e os acessórios juntos.

## Organização

| Pasta | Responsabilidade |
| --- | --- |
| `scenes/` | Cena inicial do jogo. |
| `scripts/autoload/GameManager.cs` | Estado, regras, comandos e persistência. |
| `scripts/data/Catalog.cs` e `GameData.cs` | Catálogo de itens, fases, humores, conquistas e modelo do progresso. |
| `scripts/ui/Main.cs`, `UiKit.cs`, `PetPortrait.cs` e `StatBlock.cs` | Telas, navegação, tema e componentes reutilizáveis. |
| `scripts/audio/Melody.cs` | Síntese da melodia. |
| `assets/pets/` e `assets/icons/` | Arte original e ícones fornecidos no protótipo. |
| `art/source/` | Fontes de arte, incluindo o arquivo Krita; fora da importação do jogo. |
| `tests/StateTests.cs`, `UiTests.cs` e `TestRunner.cs` | Testes C# de regras e integração da interface. |
| `project.cmd` e `tools/Launcher/` | Entrada do CMD e launcher C# para compilação, execução e verificações. |
| `docs/` | Mapeamento dos requisitos e regras finais. |

## Progresso e backup

O progresso é salvo após ações, a cada dez segundos e ao sair/pausar. O arquivo fica em `user://calopset/progress.json`, dentro da pasta de dados de usuário do Godot, e a cópia automática anterior usa o sufixo `.bak`.

O formato continua sendo **JSON versão 1**, compatível com os salvamentos e backups da implementação anterior deste projeto Godot. A migração para C# preserva os nomes dos campos e as regras de validação. Progresso antigo com a fase adulta é carregado como filhote, preservando moedas, estoque, crescimento e histórico de conquistas.

Em **Ajuda → Exportar backup**, guarde uma cópia JSON onde preferir. **Restaurar backup** valida o arquivo e pede confirmação antes de substituir o progresso. Arquivos inválidos são recusados; quando o save principal está corrompido, o jogo tenta recuperar a cópia automática. Se ambas falharem, preserva os arquivos até uma ação explícita de criar, restaurar ou reiniciar. **Recomeçar com outro ovo** também exige confirmação.

## Testar pela linha de comando

Na raiz do projeto, execute:

```cmd
project.cmd test
project.cmd capture
```

O ponto de entrada é a cena **`tests/TestRunner.tscn`**, associada a `tests/TestRunner.cs`. Ela aceita os argumentos de usuário **`--suite=state`**, **`--suite=ui`** e **`--suite=all`**, informados após o separador `--` do Godot. `test` seleciona `all` com `--headless`; `capture` seleciona `ui` com renderização.

As suítes usam progresso isolado e acionam os controles por código C#, sem controlar mouse ou tela. A variável de ambiente `CALOPSET_SAVE_PATH` permite redirecionar o arquivo de progresso durante outras verificações. As capturas programáticas ficam em `.work/ui-*.png`.

As regras e a relação RF01–RF13 estão em [docs/REQUISITOS.md](docs/REQUISITOS.md). A validação em dispositivo Android real ainda não foi executada: não há dispositivo/SDK configurado para essa etapa. Nenhum APK foi validado.
