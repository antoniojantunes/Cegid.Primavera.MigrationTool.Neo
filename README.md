# Interstellar Migration Tool — versão desktop (.NET / DevExpress v21.2)

Réplica em WinForms + DevExpress WinForms v21.2 do protótipo HTML
`primavera-interstellar-migration.html`: assistente de 5 passos para migrar
artefactos de uma instalação Primavera local para uma subscrição Interstellar
Cloud.

## Como abrir

1. Garantir que o **DevExpress WinForms v21.2** está instalado na máquina
   (regista as DLLs na GAC e no NuGet local feed usado pelo Visual Studio).
2. Abrir `Interstellar.MigrationTool.sln` no Visual Studio 2019/2022.
3. Se o Visual Studio não resolver as referências DevExpress automaticamente,
   defina a variável de ambiente/propriedade MSBuild `DXREFERENCEPATH` para a
   pasta de instalação, por exemplo:
   `C:\Program Files (x86)\DevExpress 21.2\Components\Bin\Framework\`
   (ou substitua as referências por NuGet packages do feed local da
   DevExpress, que é a forma recomendada em instalações mais recentes).
4. Compilar (.NET Framework 4.7.1, WinForms, `AnyCPU`).

## Arquitectura

```
Interstellar.MigrationTool/
├── Program.cs                      # bootstrap + skin DevExpress
├── Forms/
│   └── MainForm.cs                 # hospeda o WizardControl (5 passos)
├── WizardPages/
│   ├── AuthLocalPage.cs            # Passo 0 — Autenticação local
│   ├── SubscricaoPage.cs           # Passo 1 — Subscrição destino
│   ├── ArtefactosPage.cs           # Passo 2 — Artefactos a migrar
│   ├── RevisaoPage.cs              # Passo 3 — Revisão
│   └── ExecutarPage.cs             # Passo 4 — Execução (progresso + log)
├── Controls/
│   ├── ArtifactCardBase.cs         # cartão expansível (header + checkbox mestre)
│   ├── SimpleListCard.cs           # cartão genérico (Empresas, Instalação, Utilizadores)
│   ├── ReportsCard.cs              # cartão "Reportes customizados" (filtro Empresa + texto)
│   └── AttachmentsCard.cs          # cartão "Anexos" (filtros Empresa/Tamanho/Data)
├── Models/                         # ReportItem, AttachmentFolderItem, CompanyItem, ...
└── Services/
    ├── MigrationDataService.cs     # dados seed (equivalente ao DATA/SEL do JS)
    ├── CompanyDependencyService.cs # empresa desmarcada -> desactiva reportes/anexos
    └── MigrationSession.cs         # estado partilhado entre páginas do wizard
```

## Equivalências com o protótipo HTML

| HTML/JS                                   | C# / DevExpress                                   |
|--------------------------------------------|----------------------------------------------------|
| `DATA` / `SEL` (objectos JS)                | `MigrationDataService` (`BindingList<T>`)           |
| `art-card` / `renderItems()`                | `ArtifactCardBase` + `GridControl`/`GridView`       |
| `filterItems()` / `filterReportes()`        | `GridView.ActiveFilterString`                       |
| `filterAnexos()` (tamanho/data/empresa)     | 3 `ComboBoxEdit` + `ActiveFilterString` combinado    |
| `refreshCompanyDependencies()`              | `CompanyDependencyService` (reage a `PropertyChanged`) |
| `toggleExpand()` / `.expanded`              | `ArtifactCardBase.ToggleExpand()`                   |
| Wizard de 5 passos + rodapé de ligação       | `WizardControl` (DevExpress.XtraWizard) + `PanelControl` de rodapé |
| Execução simulada com `setTimeout` + log     | `async/await` + `Task.Delay` + `MemoEdit`           |

## Lógica de negócio preservada

- **Dependência empresa → artefacto**: tal como no HTML, desmarcar uma
  empresa em "Empresas (BDs)" desactiva (e desmarca) automaticamente os
  Reportes/Anexos associados a essa empresa; a selecção anterior do
  utilizador é restaurada se a empresa for marcada de novo
  (`CompanyDependencyService`, equivalente a `refreshCompanyDependencies()`).
- **Perfil obrigatório**: só o utilizador `administrador` passa a validação
  de perfil "Administrador de Sistema" na página de autenticação local.
- **Subscrição única**: seleccionar uma subscrição Interstellar desmarca
  automaticamente as restantes (equivalente ao rádio-comportamento do HTML).

## Notas importantes / limitações assumidas

- **Sem compilador disponível neste ambiente**: o código foi escrito e
  revisto manualmente (chavetas balanceadas, tipos e namespaces coerentes),
  mas **não foi compilado** contra o SDK real do DevExpress v21.2, que não
  está instalado neste sandbox. Alguns nomes exactos de métodos/eventos/enums
  do DevExpress (por exemplo em `WizardControl`, `SearchControl`) podem
  diferir ligeiramente consoante a build exacta do v21.2 instalada —
  confirme com o IntelliSense do Visual Studio ao abrir a solução e ajuste
  se necessário. A arquitectura, o fluxo e a lógica de negócio estão
  completos; o risco está confinado a pequenas assinaturas de API.
- **UI construída em código** (sem ficheiros `.Designer.cs`): dado que os
  cartões de artefactos são gerados dinamicamente (tal como `renderItems()`
  no JS), optou-se por construir a interface inteiramente em código nos
  construtores, em vez do Designer do Visual Studio. É 100% editável depois
  no Visual Studio, só não aparece pré-desenhada no editor visual.
  Se preferir o fluxo clássico com `.Designer.cs`, a estrutura dos
  construtores pode ser transposta directamente.
- **Dados fictícios**: os mesmos dados de demonstração do protótipo HTML
  (3 empresas, 27 reportes, 8 pastas de anexos, 12 utilizadores).
- **Migração simulada**: tal como no HTML, a execução não liga a nenhum
  Primavera/Interstellar reais — apenas simula progresso e log.

## Próximos passos sugeridos

1. Abrir no Visual Studio e resolver quaisquer pequenos ajustes de API
   assinalados pelo IntelliSense/compilador (ver nota acima).
2. Substituir `MigrationDataService` por chamadas reais à API local do
   Primavera e à API do Cegid Account / Interstellar.
3. Substituir os glyphs Unicode dos ícones por SVG icons reais da
   `DevExpress.Images.v21.2` (biblioteca de ícones do produto).
