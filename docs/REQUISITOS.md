# Requisitos e regras do PSITA

Este documento relaciona RF01–RF13 do relatório fornecido à implementação em Godot 4.7.2 .NET, com lógica e testes exclusivamente em C#. O projeto `Psita.csproj` usa `net10.0` no computador e `net9.0` no Android, com SDK .NET 10. As decisões visuais consideram o conteúdo atual de `CALOPSET_v2.zip`; as imagens antigas do Word não definem a interface. Os números abaixo especificam as regras finais do jogo e ficam centralizados em `scripts/data/Catalog.cs`; o modelo do progresso está em `scripts/data/GameData.cs`.

## Mapeamento funcional

| ID | Requisito | Implementação |
| --- | --- | --- |
| RF01 | Criar calopsita | Criação com espécie fixa Calopsita, estado inicial padronizado, ovo, inventário e saldo próprios. Uma calopsita existente só é substituída pelo fluxo explícito de reinício ou restauração. |
| RF02 | Definir nome | Nome obrigatório com até 18 caracteres; aceita letras Unicode e acentos, números, espaços, hífen e apóstrofo. Remove espaços nas extremidades e agrupa espaços internos repetidos. Símbolos e caracteres de controle são recusados, inclusive em backups. |
| RF03 | Visualizar pet | Retrato, nome, fase, estado, mensagem e quatro indicadores padronizados: saciedade, higiene, energia e alegria. O filhote usa os sprites originais de humor da calopsita adulta e o alinhamento original dos acessórios; o ovo mantém sua arte específica. |
| RF04 | Alimentar | Fruta e sementes devem estar no inventário. Uma ação útil consome uma unidade, recupera saciedade e concede moedas. Sem estoque ou com a necessidade cheia, a ação é recusada sem consumir recursos. |
| RF05 | Higienizar | Sabão e lenço têm efeitos predefinidos e exigem estoque. Recuperam higiene, consomem uma unidade e exibem o estado temporário de banho. |
| RF06 | Descansar | Sono contínuo iniciado ao apagar a luz: recupera cinco pontos de energia por minuto, sem ganho instantâneo. O estado e a recuperação continuam entre sessões. Acordar é uma ação explícita, inclusive com energia cheia. |
| RF07 | Brincar | Bolinha e música são atividades distintas. A bolinha consome inventário e recupera 15 de alegria; música não consome item e recupera 8. Música também toca uma melodia gerada nativamente. |
| RF08 | Receber recompensas | Seis conquistas verificam condições de nascimento e cuidado. Cada objetivo libera um bônus que precisa ser resgatado e só pode ser recebido uma vez. |
| RF09 | Personalizar | Chapéu e laço só podem ser equipados quando possuídos. É possível trocar ou remover o acessório. A seleção pode ser preparada no ovo, mas a arte do acessório aparece após o nascimento. |
| RF10 | Salvar progresso | JSON com versão e validação de estrutura/tipos/limites, autosave, arquivo temporário de gravação, cópia `.bak`, recuperação e tratamento de falhas. Exportação e restauração permitem cópias independentes. |
| RF11 | Feedback visual | Mensagens de ação/erro, indicação de salvamento, barras com valores, estados visuais, realce da fase e confirmações de compra, restauração e reinício. |
| RF12 | Acompanhar evolução | Duas fases ativas: ovo e filhote. A tela de evolução mostra a sequência, a fase atual e o nascimento. O crescimento do filhote continua registrado até 60 pontos sem abrir uma nova fase. O código da fase adulta fica comentado para uso futuro. Não há botões de depuração no fluxo de jogo. |
| RF13 | Comprar itens | Loja organizada em alimentos, higiene, brinquedos e acessórios. Compras confirmadas debitam o preço e adicionam o item ao estoque; saldo é validado novamente na execução. Cosméticos são únicos. |

## Estado inicial e evolução

- Saldo inicial: **120 moedas**.
- Estoque inicial: cinco frutas, três porções de sementes, dois sabões, dois lenços e uma bolinha; nenhum cosmético.
- Indicadores iniciais: saciedade 70, higiene 85, energia 65 e alegria 75.
- Cada aquecimento adiciona 34 pontos de calor, limitado a 100. O **terceiro aquecimento** faz o ovo chocar.
- Cada cuidado que efetivamente melhora uma necessidade adiciona dez pontos de crescimento, limitado a **60 pontos, equivalentes a seis cuidados úteis**. A calopsita permanece filhote após atingir esse limite.
- Cuidados de alimentação, higiene, descanso e brincadeira ficam disponíveis após o nascimento. Compras e pré-seleção de acessórios também podem ocorrer durante a fase de ovo.
- Durante o sono, alimentação, higiene e brincadeiras ficam bloqueadas; loja, personalização e consultas continuam disponíveis. Ao acordar após recuperar pelo menos um ponto de energia, o sono conta uma única ação de cuidado e descanso, sem conceder moedas.
- A apresentação de filhote usa a arte original da adulta, incluindo todos os humores e o alinhamento de chapéu e laço. O nascimento continua exigindo três aquecimentos.

## Necessidades e estados

Todos os indicadores variam de **0 a 100**; valores maiores representam melhor atendimento da necessidade. A chave interna `fome` é apresentada como **Saciedade** para tornar esse sentido explícito.

| Indicador | Redução por minuto |
| --- | ---: |
| Saciedade | 3 |
| Higiene | 2 |
| Energia | 1,5 |
| Alegria | 2,5 |

O desgaste ocorre com o jogo aberto e ao recuperar o tempo ausente. Em cada retorno/carga, o desgaste considera no máximo **30 minutos**. Durante o sono, a energia ganha **5 pontos por minuto**, em vez de diminuir, e usa todo o intervalo ausente até atingir 100; as demais necessidades mantêm o limite de desgaste offline. O ovo não sofre desgaste. O tempo negativo não aumenta indicadores e todos os valores permanecem nos limites.

A necessidade mais baixa entre as que estiverem abaixo de 35 determina o estado de atenção: fome, sujeira, cansaço ou tédio. Quando todos os indicadores estão em pelo menos 70, o estado é Contente; nos demais casos é Tranquila. Após alimentação, higiene ou brincadeira, o feedback correspondente permanece por dois segundos de relógio monotônico antes de voltar ao estado calculado, independentemente da velocidade da simulação. A interface exibe a troca no primeiro frame após o prazo.

Enquanto dorme, o estado exibido é **Dormindo** e o retrato usa `dormindo_1.png` até `dormindo_3.png`, com fundo noturno feito por controles nativos. A indicação de sono já faz parte das novas artes. Há barra de energia e previsão até completar a recuperação. A animação e o estado de sono permanecem até o jogador acordar a calopsita. Energia baixa enquanto acordada usa a sequência `cansado`.

## Catálogo, efeitos e economia

| Item | Categoria | Preço | Efeito por uso | Moedas por uso |
| --- | --- | ---: | --- | ---: |
| Fruta | Alimentos | 10 | +18 saciedade | 3 |
| Sementes | Alimentos | 5 | +18 saciedade | 3 |
| Sabão | Higiene | 10 | +15 higiene | 5 |
| Lenço | Higiene | 8 | +10 higiene | 5 |
| Bolinha | Brinquedos | 25 | +15 alegria | 8 |
| Chapéu | Acessórios | 50 | Acessório permanente | — |
| Laço | Acessórios | 35 | Acessório permanente | — |

Música é uma atividade gratuita, sem consumo de inventário: **+8 alegria e +3 moedas**. A melodia é sintetizada em `scripts/audio/Melody.cs`; não depende de gravações ou serviços externos. O sono recupera **5 pontos de energia por minuto**, sem conceder moedas.

Itens consumíveis utilizam uma unidade por ação. Necessidades já cheias impedem consumo, ganho de moedas e crescimento por aquela ação; música e descanso também recusam ações sem efeito. Ganhos são limitados a 100. A loja impede saldo negativo, quantidades inválidas, item inexistente e repetição de cosméticos já possuídos. Cancelar a confirmação não altera saldo nem inventário.

## Conquistas

| Conquista | Condição | Bônus em moedas |
| --- | --- | ---: |
| Olá, mundo! | Chocar o ovo. | 15 |
| Primeira alimentação | Usar um alimento pela primeira vez. | 20 |
| Penas limpinhas | Usar um item de higiene pela primeira vez. | 15 |
| Hora da diversão | Realizar uma brincadeira. | 15 |
| Tudo em equilíbrio | Alcançar os quatro indicadores em pelo menos 70 após o nascimento. | 25 |
| Uma rotina de carinho | Completar dez cuidados úteis. | 30 |

Conclusão e resgate são estados separados, preservados no save. O resgate exige objetivo concluído e ainda não resgatado; tentativas repetidas não concedem moedas. A conquista adulta `grownUp` fica comentada e não aparece entre os seis objetivos ativos.

## Persistência, recuperação e controle do usuário

O save fica em `user://calopset/progress.json` e a cópia automática usa `progress.json.bak`. O estado inclui nome, moedas, necessidades, inventário, acessório, fase, aquecimento, crescimento, marcadores de tempo, contadores e conquistas. Há salvamento a cada ação relevante, a cada dez segundos durante uma partida e ao sair/pausar.

Os campos opcionais `is_sleeping` e `sleep_start_energy` preservam o sono e a energia inicial de cada repouso. Saves anteriores continuam válidos e iniciam acordados. O tempo pendente é aplicado antes dos comandos e das gravações, para não perder recuperação ou desgaste ao salvar. Atualizações periódicas usam relógio monotônico; o timestamp UTC persistido permite recuperar o intervalo entre sessões.

`scripts/autoload/GameManager.cs` preserva o formato **JSON versão 1** da implementação anterior deste projeto Godot. Os nomes dos campos permanecem compatíveis, permitindo continuar salvamentos existentes e restaurar backups válidos anteriores à migração para C#. Arquivos com fase `adulto` são convertidos para `filhote`, preservando moedas, estoque, crescimento e histórico. A conquista antiga `grownUp` e o contador `adulthood` permanecem no save quando existentes, sem permitir novos prêmios nem aumentar a contagem de recompensas disponíveis.

A leitura valida a versão e os tipos dos campos, os limites numéricos, a posse do acessório e a consistência do resgate das conquistas. Se o arquivo principal falhar, o jogo tenta a cópia anterior. Se ambos forem inválidos, fornece aviso e preserva os arquivos; novas gravações ficam bloqueadas até criar uma nova calopsita, importar um backup válido ou reiniciar explicitamente. Falhas de escrita produzem feedback de erro.

Em **Ajuda e progresso**, o jogador pode consultar **Como jogar**, exportar um backup JSON, restaurar um backup com confirmação ou reiniciar com confirmação. Backup inválido não altera o progresso atual. O reinício restaura os valores iniciais e retorna à escolha do nome; backups exportados são mantidos.

## Interface e origem dos recursos

A interface foi reorganizada com componentes nativos do Godot, botões rotulados, navegação persistente, áreas roláveis, indicadores numéricos e categorias de loja. As telas estão em `scripts/ui/Main.cs`, o tema em `scripts/ui/UiKit.cs`, o retrato em `scripts/ui/PetPortrait.cs` e os indicadores em `scripts/ui/StatBlock.cs`. Mantém a paleta do ZIP: fundo claro, grafite azulado, verde suave e pêssego. Barras, painéis, contornos e demais elementos de interface usam os recursos do próprio motor.

A flutuação do pet usa uma camada `Node2D` com filtro linear e posições fracionárias, atualizadas a cada frame. O ciclo suave de 3,6 segundos move a arte e os acessórios juntos, sem arredondar o movimento aos pixels dos controles da interface. A fase acompanha o relógio monotônico e continua ao trocar de tela.

As sequências de `assets/pet_anim/` substituem os humores estáticos do filhote. Três poses são reproduzidas em ida e volta (1–2–3–2), com ritmo próprio e transição suave por mistura das texturas originais. Alimentação usa 1–2, conforme os dois frames recebidos; `entediado_4.png` permanece em `art/source/unused/pet_anim/`, fora do ciclo e do aplicativo exportado. `com_fome` corresponde aos arquivos `fome_1.png` até `fome_3.png`. Atualizações do HUD e de acessórios não reiniciam o ciclo. O ovo conserva sua arte original.

Os sprites PNG e os desenhos SVG que já estavam incorporados ao protótipo são a única origem das ilustrações. Os arquivos originais de arte ficam preservados em `art/source/`. Não foram substituídos por sprites gerados ou obtidos de terceiros.

Somente o ovo usa recorte de transparência com `AtlasTexture` em tempo de execução. Após o nascimento, o filhote exibe o PNG completo do humor correspondente e a sobreposição original dos acessórios. As artes da adulta continuam sendo usadas pelo filhote. O arquivo recebido `filhote.png` fica preservado entre os recursos originais, mas não é usado na apresentação do jogo.

## Verificação e limite de plataforma

`tests/StateTests.cs` verifica as regras, economia, limites, persistência, recuperação de corrupção, importação e migração da fase adulta legada. `tests/AnimationTests.cs` confere os arquivos, a presença da calopsita em cada frame e os ciclos das animações. `tests/UiTests.cs` exercita os controles e fluxos reais da interface e verifica layouts, acessórios, avanço das poses e mistura das texturas no render. O runner C# é `tests/TestRunner.cs`, carregado pela cena `tests/TestRunner.tscn`, com seleção por `--suite=state`, `--suite=ui` ou `--suite=all` nos argumentos de usuário do Godot.

Na raiz do projeto, use pelo CMD `project.cmd build` para compilar, `project.cmd test` para as suítes sem janela e `project.cmd capture` para as verificações visuais. `project.cmd editor` e `project.cmd run` abrem o editor ou o jogo. `project.cmd export-android` gera o APK; `project.cmd install-android` instala e abre no aparelho autorizado. O launcher, a lógica e os testes usam C#. As verificações usam dados isolados e capturas geradas por código, sem automação de mouse ou tela.

O projeto está configurado para tela em retrato e renderizador Compatibility. O APK Android ARM64 foi exportado com os modelos .NET 4.7.2 e teve assinatura, alinhamento de 16 KB e manifesto verificados. O SDK está configurado. **A execução em dispositivo Android real ainda não foi validada**, pois nenhum aparelho autorizado estava conectado. As verificações locais não comprovam instalação, ciclo de vida, áudio ou permissões em um aparelho Android. O procedimento está em `docs/ANDROID.md`.
