# Cegid Neo Migration Tool — Features e requisitos

| | |
|---|---|
| **Produto** | Ferramenta desktop de migração Primavera ERP → Cegid Neo |
| **Versão do documento** | 1.0 (rascunho para refinamento com o desenvolvimento) |
| **Autor** | Product Owner |
| **Destinatário** | Equipa de Desenvolvimento |
| **Origem dos requisitos** | Documento de requisitos "Migration Tool Primavera → Interstellar" v1.0 (14/07/2026) e evolução da ferramenta |
| **Classificação** | Uso interno |

## 1. Visão geral

A ferramenta permite a um cliente com o ERP Primavera v10 instalado localmente migrar os seus artefactos (empresas, dados da instalação, utilizadores, reportes customizados e anexos) para uma subscrição do **Cegid Neo**. O utilizador é guiado por um assistente de 7 passos. A ferramenta prepara e valida os artefactos localmente e envia-os para um storage intermédio; o deploy e o upgrade das bases de dados na subscrição destino são feitos por um processo da infraestrutura Cegid Neo, fora do âmbito da ferramenta, e podem demorar horas. O utilizador é notificado por email quando esse processo termina.

**Princípio de base:** a instalação local nunca é alterada. Toda a limpeza de objetos SQL é feita sobre uma cópia da base de dados, e é essa cópia que segue para o destino.

**Duas famílias de artefactos no repositório intermédio**
1. **Bases de dados das empresas** (backups já conformados): restauradas pela infraestrutura na subscrição destino. O backup do Priempre **não** é enviado.
2. **Dados estruturados em JSON**, extraídos de alguns dados do Priempre (perfis, acessos, aplicações por empresa), utilizadores, reportes e metadados: só são **usados no repositório intermédio**, onde o processo da infraestrutura os lê e os **insere por API** na subscrição destino. A ferramenta nunca escreve diretamente no destino. O formato é **JSON, não XML** (ver F12).

**Contexto técnico (para o desenvolvimento)**
- Aplicação WinForms, .NET Framework 4.7.1, DevExpress WinForms 21.2.3.
- Integração com o Primavera v10 através da API da plataforma (`StdPlatBS`, `AdmBS`, `RegistryPrimavera`), com as assemblies carregadas da pasta APL da instalação.
- Autenticação cloud pelo fluxo OAuth 2.0 *device authorization* (Cegid Account).

**Fluxo do assistente (7 passos)**

1. Início → 2. Autenticação local → 3. Subscrição destino → 4. Artefactos → 5. Conformidade → 6. Revisão → 7. Execução

### 1.1 Mapa de features e estado actual

| ID | Feature | Prioridade | Estado actual |
|---|---|---|---|
| F0 | Assistente guiado e identidade visual | Média | Implementado |
| F1 | Autenticação na instalação Primavera local | Alta | Parcial |
| F2 | Autenticação Cegid Account e subscrição destino | Alta | Parcial (bloqueado por ClientId) |
| F3 | Selecção de artefactos | Alta | Parcial |
| F4 | Empresas (bases de dados) e dados da instalação (JSON) | Alta | Implementado |
| F5 | Utilizadores e mapeamento para Cegid ID | Alta | Parcial |
| F6 | Reportes customizados | Média | Implementado (RF-27 por definir) |
| F7 | Anexos | Média | Implementado (upload por implementar) |
| F8 | Conformidade das bases de dados | Alta | Implementado (critérios a validar) |
| F9 | Revisão e notificação por email | Alta | Implementado |
| F10 | Execução e envio para o storage intermédio | Alta | Simulado (pasta de testes) |
| F11 | Estado do deploy e do upgrade | Alta | Por implementar (dependência externa) |
| F12 | Artefactos estruturados (JSON) e contrato com o processo de deploy | Alta | Parcial (formato proposto; esquema a acordar) |

Legenda: **Implementado** = disponível e testado; **Parcial** = há requisitos por cumprir (indicados em cada feature); **Simulado** = funciona contra uma pasta de testes, falta a integração real.

---

## F0 — Assistente guiado e identidade visual

**Contexto/Problema**
A migração tem vários passos com dependências entre si (autenticação local, autenticação cloud, selecção, conformidade, revisão, execução). Sem um fluxo guiado, o utilizador pode saltar passos ou não perceber o que falta fazer. A ferramenta é entregue a clientes e consultores Primavera, pelo que deve seguir o aspeto dos restantes assistentes Primavera.

**Personas**
Administradores de Sistema Primavera e consultores que executam a migração.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Menos erros e menos pedidos de suporte durante a migração.
- Imagem coerente com os produtos Cegid/Primavera.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- Percorrer a migração num assistente de 7 passos, com botões "< Anterior", "Seguinte >" e "Cancelar" em português.
- Perceber em que passo se está e quantos existem, através de uma barra de passos no topo (círculos numerados, passos concluídos com visto, passo actual realçado, passos seguintes esbatidos). A barra é só gráfica, sem texto.
- Ver uma página de boas-vindas (barra lateral azul "cegid Primavera / ERP Evolution") a explicar que a migração copia os dados e não altera a instalação local.
- Cada passo valida o que é necessário antes de avançar (ver features F1, F2, F8 e F9). Cancelar pede confirmação.
- A aplicação usa o ícone Cegid e o nome "Cegid Neo" em todos os textos visíveis (título, mensagens, `manifest.json`).

**Requisitos não funcionais**
- Interface em português europeu (pt-PT).
- Janela com tamanho mínimo 960×784; sem texto cortado nem controlos sobrepostos.
- Nomes técnicos (namespace, assembly, pastas) mantêm-se; só os textos visíveis usam "Cegid Neo".

---

## F1 — Autenticação na instalação Primavera local

**Contexto/Problema**
Para ler os artefactos de uma instalação Primavera v10 é preciso aceder-lhe com um utilizador com privilégios de Administrador de Sistema. Pedir credenciais do SQL Server obrigaria o cliente a partilhar acessos técnicos e contornaria as permissões do Primavera. Os projetos Primavera existentes (GotoPeople, RosePeople) já autenticam através da API da plataforma, e a ferramenta deve seguir o mesmo processo.

**Personas**
Administrador de Sistema da instalação local; consultor que acompanha o cliente.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Reduz o risco de segurança: não são pedidas credenciais SQL.
- Garante que só quem tem permissões completas migra os dados.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- Escolher a **linha de produto** e a **instância** (por omissão "Default"), lidas do `runtime.config` da instalação.
- Ver a **versão detectada** do Primavera.
- Autenticar com **autenticação standard** (utilizador e password Primavera).
- Autenticar com **autenticação Windows**: ao marcar "Usar Autenticação Windows", o utilizador passa a ser o utilizador Windows actual (`Environment.UserName`) e os campos ficam desactivados. A ferramenta procura o utilizador Primavera associado e autentica com ele (`AbvtApl = "ERP"`, `AutenticacaoWindows = true`, como no RosePeople).
- A ferramenta valida o perfil: só **Administrador ou Super Administrador** avança; caso contrário bloqueia com mensagem explícita.
- Se os campos estiverem preenchidos e o utilizador ainda não se autenticou, carregar em "Seguinte" autentica automaticamente.
- Após autenticar, é mostrado um resumo: utilizador, perfil, instância e número de empresas detectadas. A ferramenta carrega nesse momento os artefactos da instalação.
- Mensagens claras para: utilizador inexistente, password inválida, utilizador desactivado, sem utilizador associado ao login Windows.

Por implementar / a decidir:
- **RF-02 (b)** — modo de autenticação local "Cegid Account" (email e password da conta Cegid). Foi retirado a pedido; (a confirmar) se se mantém no âmbito.

**Requisitos não funcionais**
- As credenciais nunca são guardadas em disco (RNF-02). A password não aparece em registos.
- A instalação local não é alterada durante a autenticação.
- Compatibilidade com Primavera v10 (linhas Evolution e Executive); as assemblies são carregadas da pasta APL da instalação.
- Nota: a autenticação Windows só foi validada até à consulta do utilizador associado; falta um teste com um login Windows associado a um utilizador Primavera.

---

## F2 — Autenticação Cegid Account e selecção da subscrição destino

**Contexto/Problema**
A migração tem de ir para uma subscrição Cegid Neo concreta e o cliente pode ter várias. É necessário identificar o utilizador na cloud Cegid e listar as subscrições a que tem acesso, sem que a ferramenta veja a sua password.

**Personas**
Administrador / responsável da subscrição Cegid Neo do cliente.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Evita enviar dados para a subscrição errada.
- Autenticação segura (a password só é introduzida no browser da Cegid, com MFA/SSO quando existir).

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- Carregar em "Autenticar com Cegid Account": abre o browser no endereço de verificação e a ferramenta mostra o código de confirmação e aguarda. Um segundo clique cancela.
- Após autenticar, ver o email da conta e a **lista de subscrições activas** (identificador e nome), obtida da API de aplicações da Cegid.
- Seleccionar **uma única** subscrição destino; seleccionar outra desmarca a anterior.
- Ver os detalhes da subscrição seleccionada (nome e chave) e confirmá-los de novo no passo Revisão.
- O token é renovado automaticamente quando está prestes a expirar.

Por implementar / a decidir:
- **ClientId próprio da ferramenta**: foi removido o ClientId do GotoPeople. Sem ele o botão mostra "Cegid Account não configurado" e **o fluxo fica bloqueado**. É preciso registar a ferramenta no portal de aplicações Cegid (e dizer se o cliente é público ou confidencial). Os valores `Cegid.ClientId`, `Cegid.AppsBaseAddress` e `Cegid.AppGroup` estão no `App.config`.
- **Grupo de aplicações** (`Cegid.AppGroup`): está em `rosepeople` (do GotoPeople); (a confirmar) o grupo das subscrições Cegid Neo.
- **RF-07**: tornar obrigatória a escolha de uma subscrição para avançar (hoje só há um aviso na Revisão).
- A API de subscrições não devolve região; a coluna fica vazia.

**Requisitos não funcionais**
- Comunicação cifrada (RNF-01: TLS 1.3 ou superior). Nota técnica: o .NET Framework 4.7.1 não permite garantir TLS 1.3; avaliar passar a 4.8 ou superior.
- Nenhum segredo de aplicação fica no código, no repositório ou em ficheiros de configuração em claro (RNF-02).
- Timeout e mensagens claras quando o servidor de identidade não responde ou recusa o cliente.

---

## F3 — Selecção de artefactos

**Contexto/Problema**
Nem todos os clientes querem migrar tudo: podem querer só algumas empresas, utilizadores, reportes ou anexos. Listas longas (utilizadores, reportes, anexos) são difíceis de gerir sem filtros. Há também dependências: reportes e anexos pertencem a empresas, e não faz sentido migrá-los se a empresa não for migrada.

**Personas**
Administrador de Sistema; consultor de migração.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Permite migrações parciais e faseadas, reduzindo tempo e volume de dados.
- Menos erros por selecção de itens que não fazem sentido no destino.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- Activar/desactivar cada tipo de artefacto de forma independente: Empresas (BDs), Dados da instalação (JSON), Utilizadores, Reportes customizados e Anexos. Cada cartão mostra "N de M seleccionados".
- Expandir cada artefacto e escolher itens individualmente.
- Usar as acções rápidas "Todos" e "Nenhum" por artefacto.
- Pesquisar por texto nos reportes (e no detalhe dos anexos).
- **Dependência empresa → artefactos**: desmarcar uma empresa esconde os reportes e anexos dessa empresa e retira-os da selecção. Ao voltar a marcar a empresa, a selecção anterior é reposta.
- Ver as opções de migração: verificar integridade, backup automático, modo de teste (*dry-run*) e ignorar erros não críticos.

Por implementar / a decidir:
- **RF-09a** — ver quais as empresas com o mesmo código já existentes no destino (depende de API Cegid Neo).
- **RF-09b** — apresentar os artefactos que já existem no destino, para o utilizador os poder desmarcar; se ficarem seleccionados, são ignorados na migração.
- **RF-12** — pesquisa por texto também nos **utilizadores**; nos anexos, filtros por **entidade associada**, **data** e **tamanho** (hoje há empresa e "a partir de"; o filtro por tamanho foi retirado e o filtro por tabela não existe na lista principal).
- A opção "Criar backup automático na origem" não tem efeito próprio (os backups já fazem parte da migração): (a confirmar) retirar ou redefinir.

**Requisitos não funcionais**
- Listas com milhares de linhas devem manter-se fluidas (grelhas com filtro no cliente).
- A selecção do utilizador não se perde ao navegar entre passos.

---

## F4 — Empresas (bases de dados) e dados da instalação (JSON)

**Contexto/Problema**
As empresas são as bases de dados de negócio do cliente. A instalação (Priempre) guarda perfis de utilizador, permissões, acessos às aplicações e aplicações activas por empresa. Sem estes dados o ambiente destino não é equivalente ao de origem. Não se pretende enviar o Priempre inteiro: só alguns dos seus dados, em JSON, que a infraestrutura insere por API na subscrição destino.

**Personas**
Administrador de Sistema.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Migração completa do ambiente do cliente, sem recriar manualmente empresas e configurações.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- Detectar automaticamente as empresas da instalação (código, nome, estado Activa/Inactiva).
- Seleccionar empresas individualmente.
- Cada empresa seleccionada passa pelo processo de conformidade (feature F8) antes de ser empacotada.
- Exportar **alguns dados do Priempre em ficheiros JSON** (não há backup do Priempre) e escolher quais incluir. Hoje são 4 componentes seleccionáveis:
  - **Perfis de utilizador** (`perfis.json`): código, nome e traduções por idioma.
  - **Acessos e permissões dos perfis** (`acessos-perfis.json`): operações permitidas por perfil e aplicação, e permissões por empresa/entidade/atributo.
  - **Acessos dos utilizadores** (`acessos-utilizadores.json`): aplicações e submódulos de cada utilizador que migra.
  - **Aplicações por empresa e informação da instalação** (`instalacao.json`): origem, versão e, por empresa seleccionada, as aplicações activas.
- Os acessos dos utilizadores só incluem os utilizadores seleccionados com Cegid ID (feature F5).

Por implementar / a decidir:
- **RF-22 / RF-23** — o documento de requisitos fala em "exportar os dados da instalação (Priempre)": passa a entender-se como **dados seleccionados do Priempre em JSON**, não o backup. (a confirmar) a lista final de dados a exportar (ex.: módulos/licenciamento, parâmetros gerais) e o esquema de cada ficheiro (F12).

**Requisitos não funcionais**
- Os backups das empresas usam `COPY_ONLY` e compressão, para não interferir com os planos de backup do cliente. O Priempre não é copiado.
- Os JSON da instalação não contêm passwords nem hashes. O ficheiro de acessos dos perfis pode ter vários MB (cerca de 6,5 MB numa instalação de teste).
- Verificação de integridade do backup (`RESTORE VERIFYONLY`) quando a opção está activa.
- Bases grandes (dezenas de GB) devem poder ser canceladas a meio.

---

## F5 — Utilizadores e mapeamento para Cegid ID

**Contexto/Problema**
No Cegid Neo os utilizadores são identificados por Cegid ID. Utilizadores locais sem Cegid ID não podem ser migrados, e as passwords locais nunca devem sair da instalação.

**Personas**
Administrador de Sistema.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Os utilizadores ficam utilizáveis no destino desde o primeiro acesso.
- Evita fuga de credenciais.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- Listar todos os utilizadores da instalação, indicando se têm Cegid ID (assinalados visualmente quando não têm).
- Utilizadores sem Cegid ID ficam **excluídos por omissão**; o resumo da revisão indica quantos serão ignorados.
- Exportar os utilizadores seleccionados com o respectivo Cegid ID (`utilizadores.json`), **sem passwords**, e os seus acessos às aplicações e submódulos (`acessos-utilizadores.json`, ver F4). A infraestrutura usa estes ficheiros para criar/atribuir os utilizadores por API na subscrição destino.

Por implementar / a decidir:
- **RF-13** — pedir ao utilizador confirmação explícita da exclusão dos utilizadores sem Cegid ID.
- **RF-25** — o mapeamento efectivo de cada utilizador local para o Cegid ID **no destino** (hoje exporta-se o Cegid ID guardado na instalação).

**Requisitos não funcionais**
- Nunca exportar passwords nem hashes.
- Dados pessoais (nome, email) tratados de acordo com o RGPD; (a confirmar) política de retenção no storage intermédio.

---

## F6 — Reportes customizados

**Contexto/Problema**
Os clientes têm mapas (ficheiros `.rpt`) personalizados, registados na tabela de mapas do Priempre. Sem eles, os documentos e listagens do cliente deixam de ter o aspeto a que estão habituados.

**Personas**
Administrador de Sistema; técnico funcional do cliente.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Preserva a personalização do cliente, reduzindo o trabalho pós-migração.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- Identificar os reportes customizados (mapas marcados como customizados na tabela de mapas) e a empresa a que pertencem.
- Ver só os reportes das empresas seleccionadas (reportes sem empresa são sempre visíveis).
- Pesquisar por texto e filtrar por empresa.
- Copiar os ficheiros `.rpt` seleccionados; a pasta é obtida pela API (`DaPercursoMapasNovosEx`, por omissão `…\MAPAS\EV\NOVOS`).
- Se o ficheiro não existir na pasta, a ferramenta avisa e continua.

Por implementar / a decidir:
- **RF-27** — converter ou adaptar os reportes aos nomes da base de dados destino. O requisito está marcado "verificar se é necessário"; o desenvolvimento deve confirmar com a equipa de reporting.

**Requisitos não funcionais**
- Os ficheiros originais não são alterados.
- Reportes em falta geram aviso no registo, não erro.

---

## F7 — Anexos

**Contexto/Problema**
Os anexos (documentos associados a clientes, vendas, compras, etc.) estão registados na tabela `Anexos` de cada empresa e guardados como ficheiros numa pasta da instalação. Há muitos (dezenas de milhares nalgumas bases), nem todos têm ficheiro, e os "documentos oficiais" não devem migrar.

**Personas**
Administrador de Sistema; técnico funcional.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Preserva o arquivo documental do cliente.
- Permite migrar só os anexos recentes, reduzindo volume e tempo.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- Ver os anexos agrupados por **tabela de origem** (ex.: Clientes, Vendas, Documentos Contabilísticos, segundo o enumerado de tabelas) e por empresa, com "N de M seleccionados" e **espaço seleccionado vs. total**.
- Definir "**Anexos a partir de**" uma data: só contam os anexos com essa data ou posterior.
- Abrir a janela de **detalhe** com duplo clique numa linha: lista todos os anexos dessa linha (ficheiro, descrição, registo, data, utilizador, tamanho), com pesquisa e "Todos/Nenhum", e permite marcar/desmarcar um a um. "Guardar" grava a escolha na linha, "Cancelar" descarta, e ao reabrir mostra o estado guardado.
- **Abrir o anexo** com a aplicação por omissão do sistema (botão "Abrir anexo" ou duplo clique), através de uma cópia temporária com o nome original. Ficheiros executáveis e *scripts* (`.exe`, `.bat`, `.js`, `.ps1`, etc.) nunca são abertos.
- Os anexos com `DocumentoOficial = 1` **não são apresentados nem migrados**; os anexos sem ficheiro na pasta de anexos são ignorados (e o cartão indica quantos).
- A pasta dos anexos é obtida pela API (`DaPercursoAnexosEx`, por omissão `…\DADOS\EV\ANEXOS`) e mostrada por baixo da grelha.
- Na execução, cada anexo seleccionado é copiado com verificação **SHA-256**, e é gerado um índice `anexos.csv` com os metadados.

Por implementar / a decidir:
- **RF-12** — filtros por entidade associada e por tamanho na lista principal.
- **RF-29** — upload em partes (*multipart*) com checksum por ficheiro (o requisito diz "verificar se é necessário").
- **RNF-05** — retoma da transferência após falha de rede, sem recomeçar do zero.

**Requisitos não funcionais**
- Desempenho: carregar até ~70 000 anexos de várias empresas sem bloquear a interface ((a confirmar) limites).
- Segurança: nunca executar ficheiros do cliente; só abrir tipos seguros.
- A instalação local não é alterada (as cópias temporárias ficam na pasta temporária do utilizador).

---

## F8 — Conformidade das bases de dados

**Contexto/Problema**
As bases de dados dos clientes contêm objetos SQL criados localmente (tabelas temporárias, cópias antigas, procedures de personalização, diagramas do SSMS) que não fazem parte do esquema standard e não têm utilidade no Cegid Neo. Enviá-los pode causar falhas no deploy e no upgrade. A limpeza tem de ser feita sem tocar na base de dados de produção do cliente.

**Personas**
Administrador de Sistema; equipa de migração/consultoria.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Menos falhas de deploy e de upgrade na infraestrutura Cegid Neo.
- Evita enviar para a cloud objetos desnecessários.
- Dá ao cliente controlo e visibilidade sobre o que é removido.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- No passo "Conformidade", a ferramenta **analisa** (só em leitura) as BDs das empresas seleccionadas e mostra, por empresa, os objetos de uso local: tipo, objeto, origem ("Regra" ou "Referência"), motivo e "referenciado por (fica)".
- **Esquema standard de referência**: é lido **sempre da pasta de definição da instalação** (obtida pela API; ficheiros ESTCOMUM.SQL e ESTFKS.SQL) e nunca fica guardado na aplicação, porque muda com as actualizações. Tudo o que existe nesses scripts é standard e **nunca é proposto para remoção**. A versão do esquema usada é mostrada ao utilizador, mas sem indicar os ficheiros.
- **Origem "Regra"**: o objeto corresponde a uma regra por nome (ex.: tabelas `tmp…`, `_…`, `…_bkp`, objetos `cbn_…`, diagramas do SSMS, utilitários `Sql_testfk`). Vem marcado.
- **Origem "Referência"**: o objeto não existe no esquema standard e não corresponde a nenhuma regra. Vem **desmarcado** e visível, para o utilizador decidir (pode tratar-se de um objecto standard mais recente que os scripts).
- Prefixos sempre ignorados (standard): `DASH_*` (framework de dashboards), `TDU_*` (tabelas de utilizador) e campos `CDU_*` (a análise não remove colunas).
- Objetos referenciados por outros que ficam vêm desmarcados e a laranja.
- O utilizador **revê e aprova** a lista (pesquisa, filtro por empresa, "Todos/Nenhum") antes de avançar. O ficheiro de regras (`conformidade.rules.json`) é editável a partir da própria página.
- Na execução, por empresa: backup da BD original → **restauro numa cópia de trabalho temporária** → remoção dos objetos aprovados → backup da cópia → eliminação da cópia. **A BD de produção nunca é alterada** e é o backup da cópia que segue.
- Se a análise estiver desactualizada (os scripts mudaram, ou as empresas mudaram), a ferramenta obriga a repetir a análise.
- Se a remoção falhar, ou um objeto aprovado ainda for referenciado por objetos que ficam, **nada é removido nessa BD e ela não é enviada**; as restantes empresas continuam. O erro é mostrado e registado.
- Registo por empresa dos objetos removidos (`conformidade/<empresa>.json` e `.log`), e resumo no `manifest.json`.

Por implementar / a decidir:
- **Critérios definitivos** de "objecto SQL de uso local" (questão em aberto, secção 7 do documento de requisitos): validar as regras por omissão com a equipa de desenvolvimento.
- **Scripts desactualizados**: nas BDs já actualizadas surgem objetos standard recentes como "Referência"; usar scripts da versão instalada, ou acordar com o desenvolvimento um mecanismo para os ignorar.
- **Jobs do SQL Server Agent** vivem no `msdb`, não na BD, e não vão na cópia; (a confirmar) se têm de ser listados ao cliente.
- Permissões SQL necessárias para `RESTORE` (a validar com um login real).

**Requisitos não funcionais**
- O processo corre localmente, antes de qualquer envio (RF-14).
- Espaço em disco: a cópia de trabalho dobra o espaço e o tempo para BDs grandes; deve avisar antes de iniciar (por implementar).
- A cópia de trabalho é sempre eliminada, mesmo em caso de erro ou cancelamento.
- Auditabilidade: todos os objetos removidos ficam registados (RF-17, RNF-03).
- Nota: requisito **crítico** do documento de requisitos (secção 4.4).

---

## F9 — Revisão e notificação por email

**Contexto/Problema**
Antes de uma migração que pode demorar horas, o utilizador precisa de confirmar o que vai ser enviado, para onde, e de ser avisado no fim sem ter de manter a ferramenta aberta.

**Personas**
Administrador de Sistema.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Menos migrações para o destino errado ou com a selecção errada.
- O utilizador pode fechar a ferramenta e é notificado quando o processo termina.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- Ver o resumo: **origem** (utilizador, instância, versão) → **destino** (nome e chave da subscrição Cegid Neo).
- Ver, por tipo de artefacto: seleccionados, disponíveis e detalhe (ex.: "1 sem Cegid ID serão ignorados"; anexos "N tabelas · espaço X de Y"; objetos de conformidade a remover).
- Ver as opções de migração escolhidas.
- Indicar o **email de notificação** (obrigatório e validado; sugerido a partir da conta Cegid autenticada). Esse email é gravado no `manifest.json` para a infraestrutura o usar.
- Indicar a **pasta de testes** onde a migração é gravada (por omissão `C:\Temp\CegidNeoMigration`).
- Aviso a vermelho quando falta a subscrição destino, e a âmbar quando não há nada seleccionado.
- A ferramenta recusa avançar sem email e pasta válidos.

**Requisitos não funcionais**
- O email é dado pessoal: guardar apenas no `manifest.json` da sessão e não em registos públicos.
- A ferramenta **não envia emails**; o envio é feito pela infraestrutura Cegid Neo no fim do deploy (dependência externa).
- Nota (jornada do documento de requisitos): "entre processos o utilizador deverá ser notificado por email do estado de cada passo". A ferramenta só regista o email; as notificações intermédias dependem da infraestrutura. (a confirmar)

---

## F10 — Execução e envio para o storage intermédio

**Contexto/Problema**
A migração envolve operações longas (backups, cópias de ficheiros, verificações). O utilizador precisa de acompanhar o progresso, ter um registo exportável e poder parar. Os artefactos não vão diretamente para a subscrição: são depositados num storage genérico, de onde a infraestrutura os lê.

**Personas**
Administrador de Sistema.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Transparência e confiança durante processos longos.
- Registo auditável para suporte e para o cliente.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- Iniciar a execução e acompanhar o **progresso total** e **por artefacto**, com estado ("Pendente", "A decorrer…", "Concluído", "Sem itens", "Com erros") e um registo colorido com hora.
- Parar a execução a qualquer momento.
- Executar em **modo de teste (*dry-run*)**: não escreve nada, só regista o que faria.
- Obter, **hoje**, o resultado numa pasta de testes `<subscrição>_<data_hora>`: backups das empresas (já conformados); ficheiros JSON de perfis, acessos, informação da instalação e utilizadores; reportes; anexos (com `anexos.csv`); e `manifest.json` (origem, destino, email, opções, artefactos, totais). **Não inclui backup do Priempre.**
- Exportar o relatório (registo) da sessão e abrir a pasta de destino.
- No fim, ver o estado ("Migração concluída" / "Concluída com erros"), o volume copiado e a indicação de que o deploy na subscrição é assíncrono e fora do controlo da ferramenta.

Por implementar / a decidir:
- **RF-30** — enviar para o **storage genérico do Cegid Cloud** em vez da pasta de testes (tipo de storage, endpoints e credenciais a definir pela infraestrutura).
- **RF-31** — identificar cada envio com a subscrição destino, data/hora e **identificador único de sessão** (hoje só há subscrição e data/hora no nome da pasta e no manifest).
- **RF-34** — isolar a integração com o storage num **módulo substituível** (interface), para trocar a pasta de testes pelo storage real sem alterar o resto.
- **RF-33** — confirmar o fim do envio real para o storage.
- **RNF-05** — retoma de transferências interrompidas.

**Requisitos não funcionais**
- RNF-06: progresso em tempo real por artefacto.
- RNF-03: registo detalhado e exportável de cada sessão (a gravar também na pasta da sessão).
- RNF-01 / RF-32: TLS 1.3 em todo o envio real.
- Operações pesadas fora da *thread* da interface; a interface nunca fica bloqueada.
- Em caso de erro numa empresa, as restantes continuam (excepto se "ignorar erros não críticos" estiver desligado para erros de backup).

---

## F12 — Artefactos estruturados (JSON) e contrato com o processo de deploy

**Contexto/Problema**
Os utilizadores, perfis, acessos e restante informação da instalação não são bases de dados: são dados que a subscrição destino tem de receber por API, e não por restauro de um backup. Se a ferramenta os escrevesse directamente no destino, ficaria acoplada à API do Cegid Neo e teria de ficar aberta durante todo o processo (que pode demorar horas). Hoje o documento de requisitos original não define o formato destes artefactos nem diz quem os insere no destino.

**Personas**
Equipa de desenvolvimento da ferramenta; equipa de infraestrutura / DevOps do Cegid Neo.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Desacopla a ferramenta do destino: o cliente pode fechá-la depois do envio e recebe um email no fim.
- Um formato único e versionado reduz erros de integração e facilita o suporte.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- A ferramenta gerar, para cada tipo de dados estruturado, um ficheiro **JSON** (não XML) no repositório intermédio, dentro de uma pasta por sessão de migração.
- Todos os JSON de dados usam o **mesmo envelope**: `tipo` (ex.: `perfis`, `acessos-perfis`, `acessos-utilizadores`, `instalacao`, `utilizadores`), `versaoEsquema` (hoje 1), `geradoEm` e `dados`.
- Existir um `manifest.json` por sessão com a subscrição destino, o email de notificação, as opções, a lista de artefactos e os totais, para o processo da infraestrutura correlacionar tudo.
- O processo da infraestrutura **ler** estes ficheiros do repositório e **inserir** os dados por API na subscrição destino, depois de restaurar as bases de dados.
- A ferramenta nunca chamar a API de inserção do destino; a única chamada à API do destino prevista é a de consulta de empresas já existentes (RF-09a).

Por implementar / a decidir:
- **Esquema de cada JSON** (campos, obrigatoriedade, tipos) e o **versionamento** (proposta: `versaoEsquema` inteiro, a confirmar com a infraestrutura).
- Quem é a **fonte de verdade** do esquema (a infraestrutura define, a ferramenta cumpre).
- Comportamento quando a inserção de um item falha (ex.: utilizador sem Cegid ID válido no destino): reporte ao utilizador por email/estado (ver F11).
- Se `reportes` e `anexos` também seguem como ficheiros e são registados por API, ou são copiados directamente (a confirmar).

**Requisitos não funcionais**
- Codificação UTF-8; sem dados sensíveis (passwords, hashes, tokens).
- Ficheiros grandes (dezenas de MB) devem ser gerados e lidos sem carregar tudo em memória no destino (a confirmar).
- Compatibilidade entre versões: o processo da infraestrutura deve recusar com mensagem clara uma `versaoEsquema` que não suporte.

---
## F11 — Estado do deploy e do upgrade (dependência externa)

**Contexto/Problema**
Depois de o envio terminar, a infraestrutura Cegid Neo faz o deploy na subscrição e o upgrade das bases de dados, o que pode levar horas. O utilizador precisa de saber em que estado está, e uma migração nunca deve ser apresentada como "concluída" se o upgrade falhou.

**Personas**
Administrador de Sistema; suporte Cegid.

**Impacto no Negócio (ex. Crescimento, Retenção de clientes)**
- Evita falsa sensação de conclusão e reduz chamadas ao suporte.
- Permite ao cliente e ao suporte perceber rapidamente onde um processo falhou.

**Soluções Expectáveis/Jornada do Utilizador**
Deverá ser possível:
- Consultar o estado do **deploy** (pendente, em progresso, concluído, falhado) através de um mecanismo a definir com a infraestrutura (consulta periódica ou notificação).
- Consultar o estado do **upgrade de versão** das bases de dados, como etapa distinta e posterior ao deploy (pendente, em progresso, concluído, falhado).
- Em caso de falha, mostrar a informação de erro fornecida pela infraestrutura, **sem reprocessar automaticamente**.
- Se o deploy terminar mas o upgrade estiver pendente ou falhar, mostrar "deploy concluído, upgrade pendente/falhado" e **nunca** "migração concluída" (RF-40).
- Apresentar a **confirmação final** consolidada (deploy + upgrade) (secção 6, etapa 8 do documento de requisitos).

Requisitos funcionais associados: RF-35 a RF-40. Os RF-35 e RF-38 (deploy e upgrade) são executados pela infraestrutura, não pela ferramenta.

**Requisitos não funcionais**
- Contrato de interface (API ou notificação) por definir com a equipa de infraestrutura; (a confirmar) autenticação e limites de consulta.
- Tolerância a falhas de rede ao consultar o estado; a ferramenta pode ser fechada e reaberta (a confirmar se deve retomar a consulta de uma sessão anterior).

---

## 2. Requisitos não funcionais transversais

| ID | Requisito | Prioridade | Estado |
|---|---|---|---|
| RNF-01 | Toda a comunicação cloud cifrada com TLS 1.3 ou superior | Alta | Por implementar (limitação do .NET 4.7.1) |
| RNF-02 | Credenciais nunca persistidas em disco em texto simples | Alta | Cumprido (nenhum segredo no código ou configuração) |
| RNF-03 | Registo detalhado e exportável de cada sessão, incluindo a conformidade | Alta | Parcial |
| RNF-04 | A instalação local nunca é alterada (excepto cópias de trabalho temporárias) | Alta | Cumprido |
| RNF-05 | Retoma de transferência de anexos após falha de rede | Média | Por implementar |
| RNF-06 | Progresso em tempo real por artefacto | Média | Cumprido |

## 3. Dependências e questões em aberto

1. **ClientId (e tipo de cliente) da ferramenta** no portal de aplicações Cegid e **grupo de aplicações** das subscrições Cegid Neo. Sem isto a feature F2 não funciona.
2. **Storage intermédio**: tipo (ex.: Azure Blob Storage), SDK/API, modelo de autenticação e credenciais (infraestrutura).
3. **Contrato de estado do deploy e do upgrade** (API ou notificação) (infraestrutura).
3.1. **Esquema dos JSON e API de inserção** (F12): campos de cada ficheiro, versão do esquema e comportamento em caso de falha de um item (infraestrutura e desenvolvimento).
4. **API do Cegid Neo** para consultar empresas e artefactos já existentes no destino (RF-09a/09b).
5. **Critérios de "objecto SQL de uso local"** (F8): validar as regras por omissão e a política para objetos standard mais recentes que os scripts de referência.
6. **Política de retenção** dos artefactos no storage intermédio após deploy bem-sucedido (apagar, arquivar, prazo).
7. **Nova tentativa de migração** para uma subscrição já usada anteriormente: comportamento esperado.
8. **RF-27** (adaptar reportes) e **RF-29** (upload em partes): confirmar se são necessários.
9. **Autenticação local por Cegid Account (RF-02 b)**: manter ou retirar do âmbito.
10. **TLS 1.3**: avaliar a migração para .NET Framework 4.8 ou superior.
11. **Validações pendentes com ambiente real**: login Windows com utilizador associado; permissões SQL para `RESTORE`; execução completa da migração com um login real.
12. **Email de notificação e RGPD**: política de tratamento e retenção (a confirmar).

## 4. Critérios de aceitação globais

- Um Administrador de Sistema consegue, sem ajuda, concluir os 7 passos e deixar uma migração em curso, e recebe o email no fim.
- A instalação local (bases de dados, ficheiros, configurações) fica exactamente como estava antes da migração.
- Nenhuma base de dados com falha de conformidade é enviada.
- Nenhuma password é exportada ou registada.
- Todos os textos visíveis estão em português europeu e referem "Cegid Neo".
