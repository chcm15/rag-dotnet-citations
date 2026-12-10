# rag-dotnet-citations

RAG em .NET que responde citando a fonte e se abstém quando os documentos não têm a resposta.

Projeto de estudo pessoal, com dados sintéticos.

## Problema

Um assistente que responde sobre documentos precisa mostrar de onde tirou cada afirmação e precisa saber dizer que não sabe. Sem isso, ninguém consegue conferir a resposta, e o modelo inventa quando a busca não acha nada. Esta PoC mostra o fluxo completo com um corpus pequeno: o regulamento e as perguntas frequentes de uma biblioteca comunitária fictícia, em `data/docs/`.

## Arquitetura

```mermaid
flowchart LR
    D["data/docs/*.md"] --> C["MarkdownChunker"]
    C --> E["IEmbeddingGenerator"]
    E --> S[("SQLite: trechos e vetores")]
    Q["Pergunta via CLI ou POST /ask"] --> QE["Embedding da pergunta"]
    QE --> R["Busca por cosseno, top-k"]
    S --> R
    R --> T{"Melhor score acima do limiar?"}
    T -->|"não"| A["Abstenção"]
    T -->|"sim"| G["IChatClient com fontes numeradas"]
    G --> V["Validador de citações"]
    V -->|"válida"| OK["Resposta, citações e scores"]
    V -->|"inválida"| RT["Nova tentativa, depois resposta extrativa"]
    RT --> OK
```

- `src/RagCitations.Core`: chunking, embeddings, armazenamento, prompt, validação e o `RagEngine`.
- `src/RagCitations.Cli`: comandos `ingest`, `ask` e `eval`.
- `src/RagCitations.Api`: minimal API com `POST /ask`.
- `tests/RagCitations.Tests`: testes xUnit.

## Como rodar

Requer o .NET SDK 10. Rode os comandos na raiz do repositório.

```bash
dotnet run --project src/RagCitations.Cli -- ingest
dotnet run --project src/RagCitations.Cli -- ask "Quantas vezes posso renovar um empréstimo?"
dotnet run --project src/RagCitations.Cli -- eval
```

Saída do `ask` no modo offline:

```text
Cada empréstimo pode ser renovado até duas vezes, desde que o item não esteja reservado por outro leitor [1].

Modo: generated | embeddings: local-hashing/hashing-tfidf-2048 | geração: local-extractive/extractive
Citações:
  [1] 03-emprestimos.md | Empréstimo de itens > Renovação
Trechos recuperados (limiar 0.150):
  [1] 0.581  03-emprestimos.md | Empréstimo de itens > Renovação
  [2] 0.162  03-emprestimos.md | Empréstimo de itens
```

A API indexa os documentos ao subir, se o banco estiver vazio:

```bash
dotnet run --project src/RagCitations.Api
curl -X POST http://localhost:5080/ask -H "Content-Type: application/json" -d '{"question":"Como agendar a sala multiuso?"}'
```

A resposta traz `answer`, `abstained`, `mode`, `citations` (número, arquivo, seção, posição e score), `sources` (todos os trechos recuperados, com score), `minScore` e `warnings`.

## Configuração

Tudo é opcional. Sem variáveis, a PoC roda offline e sem chave. Para usar um arquivo, copie `.env.example` para `.env`. Variáveis já definidas no ambiente têm prioridade.

| Variável | Padrão | Uso |
|---|---|---|
| `LLM_BASE_URL` | vazio | Endpoint de uma API compatível com OpenAI. |
| `LLM_API_KEY` | vazio | Chave do endpoint, se ele exigir. |
| `LLM_MODEL` | vazio | Modelo de chat. Com `LLM_BASE_URL`, substitui a geração extrativa. |
| `LLM_EMBEDDING_MODEL` | vazio | Modelo de embeddings. Com `LLM_BASE_URL`, substitui o gerador local. Exige rodar `ingest` de novo. |
| `RAG_DOCS_DIR` | `data/docs` | Pasta dos documentos markdown. |
| `RAG_DB_PATH` | `rag.db` | Arquivo SQLite do índice. |
| `RAG_TOP_K` | `4` | Quantos trechos vão para a geração. |
| `RAG_MIN_SCORE` | `0.15` | Limiar de abstenção, comparado ao cosseno do melhor trecho. |

## Decisões

- **Abstrações do Microsoft.Extensions.AI.** O pipeline só conhece `IEmbeddingGenerator<string, Embedding<float>>` e `IChatClient`. Trocar o provedor local por um remoto é configuração, não código.
- **Provedor falso e determinístico por padrão.** Os embeddings vêm de hashing de termos normalizados (sem acento, sem stop words, cortados em 5 letras como radical) com TF/IDF e normalização L2. A geração extrativa monta a resposta com as frases que mais cobrem os termos da pergunta. Assim a PoC roda sem chave, os testes não usam rede e o resultado se repete.
- **O cliente extrativo lê o mesmo prompt que um LLM leria.** As fontes vão numeradas em texto e o cliente offline faz o parse desse texto. Isso testa o formato do prompt e mantém um caminho só.
- **Chunking por títulos markdown.** Cada seção vira um trecho com arquivo, caminho de títulos e posição, que é o que a citação mostra. Seções longas são quebradas por frase em até 800 caracteres, e cada trecho repete até 150 caracteres do anterior para não cortar o contexto.
- **SQLite com busca em memória.** O vetor fica num blob e o cosseno é calculado numa varredura linear. Com 36 trechos isso não pesa, e não há serviço extra para subir. Um banco vetorial passa a valer a pena com dezenas de milhares de trechos, filtros por metadados, escrita concorrente ou busca híbrida.
- **Citação validada no código.** Toda marca `[n]` precisa apontar para um trecho recuperado, e a resposta precisa ter ao menos uma. Se falhar, o modelo recebe a resposta e o erro e tenta de novo uma vez. Se falhar de novo, vale a resposta extrativa, que sempre cita fontes válidas. Os campos `mode` e `warnings` registram o que aconteceu.
- **Abstenção antes da geração.** Se o melhor score fica abaixo do limiar, o LLM nem é chamado. O modelo também pode se abster com a frase combinada no prompt.
- **O índice guarda o modelo de embeddings.** Consultar com um modelo diferente do usado na ingestão gera um erro claro, em vez de scores sem sentido. A API reindexa sozinha nesse caso.

## Testes

```bash
dotnet test
```

São 58 testes xUnit, todos offline: chunker, embeddings, recuperação (cada pergunta de `data/eval/perguntas.json` precisa trazer o arquivo esperado no top-3), validador de citações, nova tentativa e fallback com um `IChatClient` roteirizado, abstenção e a API com `WebApplicationFactory`. O CI roda build, testes e varredura de segredos com gitleaks.

Resultado do comando `eval` no modo offline, com o limiar padrão de 0,15:

| Medida | Resultado |
|---|---|
| Arquivo esperado no top-1 | 17 de 20 |
| Arquivo esperado no top-3 | 20 de 20 |
| Perguntas do escopo respondidas | 19 de 20 |
| Respostas que citam o arquivo esperado | 19 de 19 |
| Perguntas fora do escopo recusadas | 5 de 5 |

A pergunta do escopo recusada foi "Posso levar um dicionário para casa?", com score 0,143. A pergunta fora do escopo com maior score foi "Como faço para trocar o óleo do carro?", com 0,139, porque "trocar" casa com "feira de trocas". A margem é pequena, e o limiar padrão prefere recusar a responder com a fonte errada.

## Limitações e próximos passos

- O gerador local só enxerga palavras em comum. "Levar para casa" não encontra "consulta local", e sinônimos se perdem. Com um modelo de embeddings real, o limiar precisa ser calibrado de novo com o comando `eval`.
- A resposta extrativa copia frases. Ela não junta nem resume informações.
- O conjunto de avaliação é pequeno e foi escrito junto com o corpus.
- A ingestão reconstrói o índice inteiro.
- Próximos passos: busca híbrida, reranking, ingestão incremental por hash de arquivo, streaming na API e uma avaliação maior com um modelo real.

## Licença

MIT. Veja [LICENSE](LICENSE).
