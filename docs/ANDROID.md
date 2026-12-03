# Testar no Android

Na pasta do projeto, execute pelo CMD:

```bat
project.cmd export-android
```

O APK de teste fica em `build\android\psita-debug.apk`. O preset `Android` usa ARM64, pacote `com.calopset.game` e versão `0.1.0` (código 1).

O nome exibido no celular é **PSITA**. O identificador interno permanece igual para atualizar a instalação anterior e preservar seus dados.

Para instalar por USB, ative as opções de desenvolvedor e a depuração USB no celular, conecte um único aparelho Android ARM64 e aceite a autorização do computador. Depois execute:

```bat
project.cmd install-android
```

## Ferramentas necessárias

- Godot **4.7.2 com .NET** e templates de exportação **4.7.2 Mono** correspondentes.
- SDK .NET compatível com o destino Android em **`net9.0`**.
- **JDK 17 ou superior**, configurado como Java SDK no Godot. Neste computador é usado o Microsoft OpenJDK 21 já instalado.
- Android SDK com **Platform 36**, **Build-Tools 36.0.0**, Command-line Tools e Platform-Tools (`adb`). O modelo oficial 4.7.2 usa API 36. O caminho do SDK também deve estar configurado no Godot.

O preset mantém o APK assinado com a chave de depuração das configurações locais do Godot. Não é necessário preencher uma chave no preset para esse teste. A chave de depuração não serve para publicar na loja.

Abra o editor com `project.cmd editor` para ele herdar o SDK .NET do projeto. No computador o jogo usa `net10.0`; na exportação Android usa `net9.0`, sem alterar os scripts C#.

O campo **SDK Alvo** do preset fica vazio para usar a versão do modelo oficial. O Godot só permite substituir esse campo quando o build Gradle está ativado. A instalação no aparelho usa o comando `install-android`; o preset não usa a descoberta automática de aparelhos do editor.

O APK inclui as cenas, os recursos e os scripts de execução. As pastas de documentação, testes, ferramentas, arte de referência e arquivos temporários ficam fora da exportação. O preset não solicita permissões adicionais nem usa plugins Android.

O projeto exclui as classes C# das suítes nas configurações `ExportDebug` e `ExportRelease`. Na publicação Android, o alvo `ExcludeAndroidStaticArchives` retira arquivos `.a` da lista de publicação: são arquivos de linkedição estática que o exportador Godot 4.7 inclui desnecessariamente. As bibliotecas de execução `.so` permanecem intactas. Essa exclusão acompanha a [correção oficial do Godot](https://github.com/godotengine/godot/pull/122774), aplicada aqui no projeto, sem modificar a instalação do editor. Não é usado trimming das DLLs nem compressão com perda das artes.

As imagens ativas ficam em `assets/`; artes únicas antigas ficam em `art/source/unused/`, ignoradas pelo Godot e pelo preset. Cópias de sprites estáticos idênticas aos primeiros frames foram removidas. O ícone do projeto reutiliza `assets/pet_anim/padrao_1.png`.

Para auditar também o conteúdo do pacote nas suítes C#, defina `PSITA_APK_PATH` com o caminho absoluto do APK antes de executar os testes. `tests/PackagingTests.cs` verifica a ausência de arquivos `.a`, das classes de teste e de imagens excedentes, além da presença das bibliotecas de execução e de todas as texturas ativas.

O APK gerado foi conferido com `apksigner`, `zipalign` e `aapt`: assinatura de depuração válida, alinhamento de 16 KB, pacote correto e arquitetura ARM64. O modelo exige Android 7.0 ou superior. O suporte Android com C# ainda é classificado como experimental pelo Godot; esse aviso não impede a exportação. O funcionamento em aparelho físico depende do teste por USB.

Referências: [exportação Android](https://docs.godotengine.org/en/4.7/tutorials/export/exporting_for_android.html) e [chave de depuração](https://docs.godotengine.org/en/4.7/classes/class_editorexportplatformandroid.html#class-editorexportplatformandroid-property-keystore-debug).
