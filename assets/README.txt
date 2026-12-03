Arte original do projeto PSITA.

pet_anim/: frames ativos recebidos, sem redesenho ou alteração dos pixels.
pets/: ovo e camada do chapéu.
icons/: ícones PNG recebidos e SVG extraídos literalmente do protótipo HTML.
../art/source/: arquivo-fonte Krita e versões ICO preservados fora da importação do Godot.
../art/source/unused/: artes únicas antigas, retiradas do app e preservadas como fonte.

Somente o ovo usa recorte de transparência com AtlasTexture em tempo de execução,
implementado em scripts/ui/PetPortrait.cs.

Ovo e filhote são as únicas fases ativas. O filhote usa os frames de pet_anim
e o alinhamento original do chapéu e do laço. Duplicatas idênticas dos sprites
estáticos foram removidas; os mesmos bytes continuam nos primeiros frames.

Três aquecimentos fazem o ovo chocar. Seis cuidados úteis levam o crescimento
a 60 pontos, sem mudar a fase. A transição para adulta e a conquista grownUp
ficam desativadas, com o código preservado em comentários.

As reações após cuidados duram dois segundos. Depois, o sprite volta a
representar as necessidades atuais do filhote.

Barras, cartões, botões e fundos são controles nativos do Godot, montados em
scripts/ui/UiKit.cs, scripts/ui/StatBlock.cs e scripts/ui/Main.cs. Toda a lógica
do jogo e dos testes está em C#, no Godot 4.7.2 .NET com SDK .NET 10,
usando net10.0 no computador e net9.0 na exportação Android.
