import { MyAbonos } from '../components/Abonos/MyAbonos';
import { FocusedOnly } from '../components/ui/FocusedOnly';
import { useAppServices } from '../context/AppServicesContext';

export default function AbonosScreen() {
  const { authentication, abonos } = useAppServices();
  // Remounts on every visit, so a saldo changed by a validation is read again.
  return (
    <FocusedOnly>
      <MyAbonos session={authentication} service={abonos} />
    </FocusedOnly>
  );
}
