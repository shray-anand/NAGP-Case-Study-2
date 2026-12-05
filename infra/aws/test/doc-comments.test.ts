// The comment rule (FR-052, R18, T011): every source file opens with a comment citing a requirement or
// decision, and every exported declaration and exported class member has a TSDoc comment.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import { it } from 'node:test';
import ts from 'typescript';
import { WORKSPACE } from './helpers.ts';

const ID = /\b(FR-\d{3}|SC-\d{3}|D\d+|R\d+)\b/;

function sourceFiles(folder: string): string[] {
  return readdirSync(folder).flatMap((name) => {
    const path = join(folder, name);
    return statSync(path).isDirectory() ? sourceFiles(path) : /\.(ts|js)$/.test(name) ? [path] : [];
  });
}

function hasDoc(node: ts.Node, text: string): boolean {
  return (ts.getLeadingCommentRanges(text, node.getFullStart()) ?? []).some((c) => text.startsWith('/**', c.pos));
}

function isExported(node: ts.Node): boolean {
  return (ts.getCombinedModifierFlags(node as ts.Declaration) & ts.ModifierFlags.Export) !== 0;
}

function name(node: ts.Node): string {
  const named = node as { name?: ts.Node };
  return named.name?.getText() ?? ts.SyntaxKind[node.kind];
}

it('every file has a header comment with an ID and every export a TSDoc comment', () => {
  const misses: string[] = [];
  for (const file of ['bin', 'src', 'scripts'].flatMap((f) => sourceFiles(join(WORKSPACE, f)))) {
    const text = readFileSync(file, 'utf8');
    const where = relative(WORKSPACE, file);
    const header = ts.getLeadingCommentRanges(text, 0)?.[0];
    if (header === undefined) {
      misses.push(`${where}: no header comment`);
    } else if (!ID.test(text.slice(header.pos, header.end + 200).split('\n').slice(0, 2).join('\n'))) {
      misses.push(`${where}: the header comment cites no requirement or decision ID`);
    }
    const source = ts.createSourceFile(file, text, ts.ScriptTarget.Latest, true);
    for (const statement of source.statements) {
      if (!isExported(statement)) {
        continue;
      }
      if (!hasDoc(statement, text)) {
        misses.push(`${where}: export ${name(ts.isVariableStatement(statement) ? statement.declarationList.declarations[0]! : statement)}`);
      }
      if (ts.isClassDeclaration(statement)) {
        for (const member of statement.members) {
          const flags = ts.getCombinedModifierFlags(member as ts.Declaration);
          if (flags & (ts.ModifierFlags.Private | ts.ModifierFlags.Protected) || ts.isClassStaticBlockDeclaration(member)) {
            continue;
          }
          if (!hasDoc(member, text)) {
            misses.push(`${where}: ${name(statement)}.${ts.isConstructorDeclaration(member) ? 'constructor' : name(member)}`);
          }
        }
      }
    }
  }
  assert.deepEqual(misses, []);
});
