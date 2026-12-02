# Desenvolvimento do CALOPSET

- Escrever todo o código do jogo e dos testes em C#. Não adicionar GDScript.
- Usar Godot com suporte a .NET e manter o projeto Calopset.csproj.
- Trabalhar pelos arquivos e pela linha de comando, sem controlar tela ou mouse.
- Manter somente ovo e filhote como fases ativas. Preservar comentados o código da transição para adulta e a conquista grownUp.
- Na fase filhote, usar os sprites de humor da calopsita adulta e o alinhamento original dos acessórios. Preservar todas as artes recebidas.
- Reutilizar as artes fornecidas em assets/; não gerar sprites novos sem pedido.
- Preservar a compatibilidade dos salvamentos JSON e validar mudanças de regras e interface pelas suítes em C#. Ao carregar um adulto da versão 1, migrar a fase para filhote sem perder moedas, estoque, crescimento ou histórico.
- Manter as reações temporárias em dois segundos; depois, exibir o estado calculado pelas necessidades.
- Comentar os blocos em português, com explicações curtas e diretas sobre sua função. Evitar comentários linha a linha.
