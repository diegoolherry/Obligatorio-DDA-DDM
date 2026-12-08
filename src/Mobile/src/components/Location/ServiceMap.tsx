import { View } from 'react-native';
import MapView, { Marker } from 'react-native-maps';
import type { ServiceMapView } from '../../services/Location/locationFormat';

// About 2 km around the position: close enough to read the streets near the bus.
const delta = { latitudeDelta: 0.02, longitudeDelta: 0.02 };

/**
 * Map of the last published position; renders a marker only when the position is current.
 * The detail remounts on every "Actualizar ubicación", so the map always opens on the new position.
 */
export function ServiceMap({ view, title }: { view: ServiceMapView; title: string }) {
  const { latitude, longitude } = view.center;
  return (
    <View
      className="h-64 w-full overflow-hidden rounded-lg border border-border-200"
      accessible
      accessibilityLabel={view.showMarker
        ? `Mapa con la última posición del servicio ${title}`
        : `Mapa sin marcador vigente: la última posición del servicio ${title} está desactualizada`}
    >
      {/* The map lives inside the detail screen's ScrollView: dragging scrolls the screen, pinching still zooms. */}
      <MapView style={{ flex: 1 }} initialRegion={{ latitude, longitude, ...delta }} scrollEnabled={false}>
        {view.showMarker && <Marker coordinate={{ latitude, longitude }} title={title} description="Última posición publicada" />}
      </MapView>
    </View>
  );
}
