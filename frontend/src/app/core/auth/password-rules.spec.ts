import { isStrongPassword } from './password-rules';

describe('isStrongPassword', () => {
  it('acepta la regla del backend: 9 a 128, mayúscula, minúscula y número', () => {
    expect(isStrongPassword('Dumbo2026x')).toBeTrue();
    expect(isStrongPassword('Ñandú2026x')).toBeTrue();
  });

  it('rechaza contraseñas que no cumplen alguna condición', () => {
    expect(isStrongPassword('Corta1')).toBeFalse();
    expect(isStrongPassword('sinmayuscula1')).toBeFalse();
    expect(isStrongPassword('SINMINUSCULA1')).toBeFalse();
    expect(isStrongPassword('SinNumeroAqui')).toBeFalse();
    expect(isStrongPassword('Aa1' + 'x'.repeat(126))).toBeFalse();
  });
});
