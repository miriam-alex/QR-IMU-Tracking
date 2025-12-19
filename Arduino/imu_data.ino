#include <Adafruit_LSM6DS3TRC.h>
#include <WiFi.h>
#include <ArduinoWebsockets.h>
#include <esp_wifi.h>

using namespace websockets;

// TODO: SET WIFI SSID
// TODO: SET WIFI PASSWORD

// --- CONFIGURATION ---
const char* ssid = "WIFI";
const char* password = "PASSWORD";
const char* ws_host = "172.20.10.6"; 
const uint16_t ws_port = 8765;

Adafruit_LSM6DS3TRC lsm6ds3;
WebsocketsClient client;

void setup() {
  Serial.begin(115200);
  
  // 1. BOOST I2C SPEED
  Wire.begin(21, 22);
  Wire.setClock(400000); // 400kHz Fast Mode

  if (!lsm6ds3.begin_I2C(0x6A)) {
    Serial.println("LSM6DS3 Not Found!");
    while (1) delay(10);
  }

  // 2. BOOST SENSOR SAMPLING RATE (ODR)
  lsm6ds3.setAccelDataRate(LSM6DS_RATE_416_HZ);
  lsm6ds3.setGyroDataRate(LSM6DS_RATE_416_HZ);

  // 3. WIFI CONNECT
  WiFi.begin(ssid, password);
  WiFi.setSleep(false);
  esp_wifi_set_ps(WIFI_PS_NONE);
  while (WiFi.status() != WL_CONNECTED) {
    delay(500);
    Serial.print(".");
  }
  Serial.println("\nWiFi Connected");

  // 4. WEBSOCKET CONNECT
  if (client.connect(ws_host, ws_port, "/")) {
    Serial.println("WebSocket Connected");
  }
}

void loop() {
  client.poll();

  if (client.available()) {
    sensors_event_t accel, gyro, temp;
    lsm6ds3.getEvent(&accel, &gyro, &temp);

    // UNITY FORMAT: A:x,y,z;G:x,y,z;M:x,y,z
    // Note: M is set to 0,0,0 as this sensor is 6-DoF
    String payload = "A:" + String(accel.acceleration.x, 3) + "," 
                          + String(accel.acceleration.y, 3) + "," 
                          + String(accel.acceleration.z, 3) + ";G:" 
                          + String(gyro.gyro.x, 3) + "," 
                          + String(gyro.gyro.y, 3) + "," 
                          + String(gyro.gyro.z, 3) + ";M:0.000,0.000,0.000";

    client.send(payload);
    // ADD THIS: Small yield to let the WiFi chip breathe
    delay(1);
  } else {
    // Auto-reconnect if dropped
    static unsigned long lastRetry = 0;
    if (millis() - lastRetry > 5000) {
      client.connect(ws_host, ws_port, "/");
      lastRetry = millis();
    }
  }

  // No delay for maximum speed, or delay(2) for ~500Hz
}