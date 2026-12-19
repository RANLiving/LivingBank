# Changelog

Formato das versões: `AAAA.MM.DD-n`, gerado no build (n = nº de commits do dia).

## Em desenvolvimento (ainda não publicado)

- Alertas de saldo mínimo por conta, com email aos administradores (rearma a 5% acima do limite).
- Categorias automáticas por palavra-chave, com recálculo e correção manual por movimento.
- Filtro de movimentos por categoria; página de regras de categoria (Admin).
- Página de saúde do sistema (Admin): falhas de sincronização, consentimentos a expirar e possíveis duplicados.
- Resumo semanal por email aos administradores (segunda-feira, 08:00 UTC): saldos, fluxo de 7 dias e alertas.
- Aviso por email quando o consentimento PSD2 está a 10 dias de expirar (ou já expirou), uma vez por dia e conta.
- Cenários de tesouraria na página Relatórios: acrescentar faturas ou cobranças previstas e ver o saldo projetado (não é guardado).
- Semáforo por conta na página Relatórios (verde, amarelo ou vermelho, conforme autonomia, alertas e consentimento).
- Simulação de stress: entradas a cair de 0 a 80%, com saldo a 90 dias e dias até zero.
- Ao recategorizar um movimento, o Admin recebe a sugestão de criar uma regra para contrapartes semelhantes.
- "Não é duplicado": marca um grupo de possíveis duplicados para deixar de aparecer (nova tabela, migração `AddDuplicateDismissals`).
- Página Planeamento: contas a pagar e a receber. Pagamentos de 1 000 EUR ou mais precisam de aprovação de outro Admin (quem cria não aprova). Estados: por aprovar, aprovado, rejeitado, liquidado. Só os aprovados entram na previsão.
- Orçamentos mensais por categoria, com orçamento vs real, variância e percentagem executada.
- Consolidado por empresa e moeda na página Relatórios (moedas nunca são somadas).
- Trilha de auditoria para a direção: alertas, categorias, planeamento, orçamentos, sincronizações e exportações, últimos 30 dias.
- Exportação CSV para o contabilista (últimos 12 meses): separador ponto e vírgula, UTF-8 com BOM, débito e crédito em colunas separadas.
- Página Relatórios: fluxo mensal com proporção entradas/saídas e previsão de saldo a 30/60/90 dias, com dias de autonomia ao ritmo atual.

## 2026.12.18-1

- Versão visível na web e na app.
- Página de changelog, servida pelo VPS e mostrada na web e na app.
- Definições: bloqueio por inatividade, biometria, intervalo de verificação de atualizações e idioma.
- Bloqueio com biometria ao voltar à app depois de inatividade (só na app Android/iOS).
- Verificação de atualizações a partir do VPS, com aviso e ligação para transferir a versão nova.
- Correção das rotas da API quando publicada no VPS (IIS).
