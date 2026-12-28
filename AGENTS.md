# Puzzli — API de autenticação

## Revisão de alterações Puzzli

Em cada desenvolvimento, executa as duas revisões após a última alteração, mesmo sem pedido de commit ou push. Se houver correções, repete as revisões sobre a versão final. Não consideres o desenvolvimento concluído sem ambas as revisões. Se a delegação estiver indisponível, reporta a limitação e faz a revisão manual prevista abaixo.

Para ativar a verificação local de pushes para master num novo clone, confirma que não há hooks existentes. Instala os três ficheiros e os dois perfis revistos de `.githooks/` em `.git/hooks/` com `install -m 755 .githooks/pre-push .git/hooks/pre-push` e `install -m 644 .githooks/check-history.py .githooks/review.schema.json .git/hooks/`. Instala também os perfis com `install -m 644 .github/agents/puzzli_auth_*.agent.md .git/hooks/`. Usa `git config --local core.hooksPath .git/hooks`. Mantém a cópia instalada independente da branch e atualiza-a apenas após revisão. O hook requer Codex CLI autenticado e Python 3. Não contornes as verificações. Os processos do hook seguem exclusivamente o perfil recebido e não delegam.

Para alterações ou revisões de código, contratos, migrations, dependências ou configuração da API, delega a revisão em paralelo a `puzzli_auth_architecture` e `puzzli_auth_security`. Inicia um subagente de leitura por função, com o nome indicado, e passa-lhe integralmente as instruções de `.github/agents/<nome>.agent.md`. Esta instrução aplica-se ao agente principal. Os revisores não delegam.

1. Antes de implementar, consulta as referências dos agentes e identifica os riscos do fluxo afetado. Para uma revisão, usa o âmbito indicado pelo utilizador.
2. Após implementar, envia aos dois agentes o objetivo, os ficheiros afetados e o diff, incluindo ficheiros novos. Pede uma revisão independente e aguarda ambas as respostas. Se o ambiente não disponibilizar os agentes, lê os respetivos perfis e faz as duas revisões diretamente, indicando essa limitação.
3. Confirma os problemas com evidência. Em tarefas de implementação, corrige os problemas relevantes e volta a verificar as alterações. Em tarefas de revisão, reporta os achados sem editar. Executa as verificações adequadas ao âmbito, incluindo `dotnet build Otw.Puzzli.Api.Authentication.sln` e revisão do SQL gerado para migrations. Não uses dados reais ou credenciais para testes.
4. Antes de concluir, indica o resultado das duas revisões, os testes executados e os riscos pendentes. Não declares uma revisão concluída sem evidência. Se houver um problema grave por resolver, assinala-o antes de recomendar a publicação.
