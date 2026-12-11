const clp = new Intl.NumberFormat('es-CL', { style: 'currency', currency: 'CLP', maximumFractionDigits: 0 });

const clpWithFractions = new Intl.NumberFormat('es-CL', { style: 'currency', currency: 'CLP', maximumFractionDigits: 2 });

export function formatPrice(price: number, preserveFractions = false): string {
  return (preserveFractions ? clpWithFractions : clp).format(price);
}
