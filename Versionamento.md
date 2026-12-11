# Versionamento

A versão dos serviços (a API de Pedidos e o Pagamento) vem das **tags do git**, calculada pelo
[MinVer](https://github.com/adamralph/minver) na compilação. Ela vai para o `service.version` de todo trace e log, e é
por ela que o painel técnico do Kibana mostra a latência de cada versão.

Ninguém edita número de versão em arquivo nenhum: quem decide a versão é a tag que você cria.

## Como se lê a versão

| Onde está o commit | Versão | O que significa |
|---|---|---|
| No commit da tag `v1.1.0` | `1.1.0` | A versão lançada. |
| 3 commits depois da tag, ainda sem tag nova | `1.1.1-alpha.0.3` | A próxima versão, ainda não lançada; o `3` é quantos commits vieram depois da tag. |
| Num repositório sem nenhuma tag | `0.0.0-alpha.0.70` | Falta a primeira tag; o `70` é quantos commits o repositório tem. |

O `alpha` marca uma versão que ainda não foi lançada. Entre os commits sem tag, o MinVer supõe que a próxima versão
será um patch (`1.1.1`); é só um palpite, e a próxima tag que você criar manda.

A ordem é sempre clara: `1.1.0 < 1.1.1-alpha.0.3 < 1.1.1 < 1.2.0`.

## Como lançar uma versão

Depois do commit, crie a tag com o número escolhido e envie-a. A tag não sobe com o `git push` comum: ela tem o push
dela.

```bash
git tag v1.2.0
git push origin v1.2.0
```

As tags levam um `v` na frente (`v1.2.0`, não `1.2.0` nem `v.1.2.0`); uma tag sem esse formato é ignorada pelo MinVer.

## Major, Minor ou Patch?

O número segue o versionamento semântico, `MAJOR.MINOR.PATCH`:

- **Patch** (`1.1.0` → `1.1.1`): uma correção que não muda o comportamento esperado, como um bug corrigido ou um
  ajuste de log.
- **Minor** (`1.1.1` → `1.2.0`): algo novo que não quebra quem já usa a API, como um endpoint novo ou um campo a mais
  na resposta. O patch volta a zero.
- **Major** (`1.2.0` → `2.0.0`): uma mudança que quebra quem já usa, como um campo removido, uma rota que mudou ou um
  contrato diferente. O minor e o patch voltam a zero.

Na dúvida entre dois, pergunte: "quem chama a API precisa mudar alguma coisa?". Se precisa, é major; se ganhou algo
novo sem precisar mudar nada, é minor; se nada mudou para quem chama, é patch.

## Como está configurado

- [`Directory.Packages.props`](Directory.Packages.props): a versão do pacote MinVer.
- Os `.csproj` da API e do Pagamento: a referência ao MinVer, só de compilação (`PrivateAssets="all"`), sem ir para o
  publish.
- [`Directory.Build.props`](Directory.Build.props):
  - `MinVerTagPrefix` com `v`, para as tags no formato `v1.2.0`;
  - `IncludeSourceRevisionInInformationalVersion` com `false`. Sem isso, o SDK do .NET acrescenta o hash inteiro do
    commit depois de um `+` (`1.1.0+8f88c8f...`), e a versão fica longa e difícil de ler.
- Os Dockerfiles copiam a pasta `.git` para o estágio de build, porque é dela que o MinVer lê as tags. A imagem final
  não leva a pasta.

## Versões antigas no Kibana

Antes do MinVer, a versão teve dois outros formatos, que continuam nos dados antigos do Elasticsearch:

- `1.0.0+8aded1d47b867fed8eec33efdb40edd1403331fb`: o hash completo do commit, que o SDK do .NET acrescentava sozinho;
- `1.0.1+231df8f`: o Nerdbank.GitVersioning, com a altura e o hash curto.

Elas aparecem ao lado das novas no painel "Latência por versão" até saírem do período escolhido.
