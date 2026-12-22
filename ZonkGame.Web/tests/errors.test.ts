import { beforeAll, expect, test, vi } from 'vitest'

let describeError: typeof import('../src/api').describeError

beforeAll(async () => {
  vi.stubGlobal('localStorage', { getItem: () => null })
  ;({ describeError } = await import('../src/api'))
})

test('explains the errors of the authorization service', () => {
  expect(describeError(400, { error: 'invalid_grant', error_description: '-' })).toBe('Неверное имя или пароль')
  expect(describeError(400, [{ Code: 'PasswordRequiresDigit', Description: '-' }])).toBe('В пароле нужна цифра')
  expect(describeError(400, [{ Code: 'Other', Description: 'Some text' }])).toBe('Some text')
  expect(describeError(502, null)).toBe('Сервер не отвечает')
})
